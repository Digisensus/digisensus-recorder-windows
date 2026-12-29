using System.Globalization;

namespace DigisensusRecorder.Core;

public sealed partial class LibraryStore : IDisposable
{
    private readonly AppDatabase database;
    private readonly AppHttp http;
    private readonly AppVersion appVersion;
    private readonly AppLanguageSettings language;
    private readonly ISettingsStore settings;
    private readonly IRecordingAudio audio;
    private readonly IFileTrash trash;
    private readonly CalendarWriter calendarWriter;
    private readonly IAppLog log;
    private readonly TimeProvider time;
    private readonly Lock gate = new();

    private IReadOnlyList<Recording> recordings = [];
    private readonly HashSet<long> transcribing = [];
    private readonly Dictionary<long, string> processing = [];
    private readonly Dictionary<long, CancellationTokenSource> transcriptionJobs = [];
    private readonly Dictionary<long, string> transcriptionErrors = [];
    private readonly Dictionary<long, string> agreementErrors = [];
    private readonly HashSet<long> summarizing = [];
    private readonly Dictionary<long, string> summaryErrors = [];
    private int transcriptRevision;
    private int agreementRevision;
    private string? connectionStatus;
    private string? summaryConnectionStatus;
    private TrialPrompt? trialPrompt;
    private long? lastTranscribedWithAccount;

    public LibraryStore(
        string folder, AppDatabase database, AISettings ai, DigisensusAccount account, AppLanguageSettings language,
        ISettingsStore settings, AppHttp http, AppVersion appVersion, IRecordingAudio audio, IFileTrash trash,
        ILinkOpener links, IAppLog? log = null, TimeProvider? time = null)
    {
        Folder = folder;
        AI = ai;
        Account = account;
        this.database = database;
        this.language = language;
        this.settings = settings;
        this.http = http;
        this.appVersion = appVersion;
        this.audio = audio;
        this.trash = trash;
        this.log = log ?? NoLog.Instance;
        this.time = time ?? TimeProvider.System;
        calendarWriter = new CalendarWriter(links);
        database.RecordingsChanged += ReloadRecordings;
        ai.Changed += StopSubmittingWhenItMust;
        ReloadRecordings();
    }

    public static string Interrupted => L.T("Transcription was interrupted. Try again.");

    public static string TookTooLong => L.T("Transcription did not finish within 2 hours. Try again.");

    private static string SignInNeeded => L.T("Sign in to Digisensus in Settings › Transcription & AI, or choose Local & Cloud API.");

    private static string AIIsOff => L.T("Transcription is off. Choose a service in Settings › Transcription & AI.");

    public string Folder { get; }

    public AISettings AI { get; }

    public DigisensusAccount Account { get; }

    public event Action? Changed;

    public event Action<long>? TranscribedWithAccount;

    public IReadOnlyList<Recording> Recordings => Locked(() => recordings);

    public IReadOnlySet<long> Transcribing => Locked(() => new HashSet<long>(transcribing));

    public IReadOnlyDictionary<long, string> Processing => Locked(() => new Dictionary<long, string>(processing));

    public IReadOnlyDictionary<long, string> TranscriptionErrors => Locked(() => new Dictionary<long, string>(transcriptionErrors));

    public IReadOnlySet<long> Summarizing => Locked(() => new HashSet<long>(summarizing));

    public IReadOnlyDictionary<long, string> SummaryErrors => Locked(() => new Dictionary<long, string>(summaryErrors));

    public IReadOnlyDictionary<long, string> AgreementErrors => Locked(() => new Dictionary<long, string>(agreementErrors));

    public int TranscriptRevision => Locked(() => transcriptRevision);

    public int AgreementRevision => Locked(() => agreementRevision);

    public string? ConnectionStatus => Locked(() => connectionStatus);

    public string? SummaryConnectionStatus => Locked(() => summaryConnectionStatus);

    public IReadOnlyList<string> AllTags => LibraryQueries.AllTags(Recordings);

    public TrialPrompt? TrialPrompt
    {
        get => Locked(() => trialPrompt);
        set => Prompt(_ => value);
    }

    public long? LastTranscribedWithAccount => Locked(() => lastTranscribedWithAccount);

    public int CallsWaitingForTranscript =>
        Locked(() => recordings.Count(recording => recording.LacksTranscript && !transcribing.Contains(recording.RowID)));

    public TrialStatus? TrialStatus =>
        Core.TrialStatus.For(AI.Service, Account.IsSignedIn, Account.Trial, Account.OffersTrial, CallsWaitingForTranscript);

    public bool OffersFreeTranscript => TrialStatus is { OpensPrompt: true };

    public bool TranscribesNewCallsByItself =>
        AI.Transcription.Provider != AIProvider.Digisensus || Account.TranscribesNewCallsByItself;

    private bool FreeCallsNeedAnAnswer =>
        AI.Transcription.Provider == AIProvider.Digisensus && (Account.TrialHasEnded || Account.OffersTrial);

    public void UseDigisensus()
    {
        if (AI.Service != AIService.Digisensus) AI.Service = AIService.Digisensus;
    }

    public void PromptForFreeCalls(bool isRecording, bool isOnboarding, string? savedFile = null)
    {
        if (TrialOffer.EndIsDue(Account.TrialHasEnded, isRecording, isOnboarding, settings))
        {
            Prompt(shown => shown ?? new TrialPrompt(IsAutomatic: true));
            return;
        }
        if (!TrialOffer.IsDue(Account.OffersTrial, CallsWaitingForTranscript, isRecording, isOnboarding, settings)) return;
        var saved = savedFile is null ? null : Recording(Path.GetFileName(savedFile));
        var waiting = saved is { LacksTranscript: true } && !Locked(() => transcribing.Contains(saved.RowID)) ? saved.Id : null;
        Prompt(shown => shown switch
        {
            null => new TrialPrompt(waiting, IsAutomatic: true),
            { IsAutomatic: true } when waiting is not null => shown with { RecordingID = waiting },
            _ => shown,
        });
    }

    private void Prompt(Func<TrialPrompt?, TrialPrompt?> next)
    {
        bool changed;
        lock (gate)
        {
            var shown = next(trialPrompt);
            changed = shown != trialPrompt;
            trialPrompt = shown;
        }
        if (changed) Changed?.Invoke();
    }

    public void Dispose()
    {
        database.RecordingsChanged -= ReloadRecordings;
        AI.Changed -= StopSubmittingWhenItMust;
        lock (gate)
        {
            foreach (var job in transcriptionJobs.Values) job.Cancel();
            transcriptionJobs.Clear();
            isDisposed = true;
        }
        StopSubmitting((_, _) => true);
    }

    public Task StartAsync()
    {
        TryDatabase(() => database.FailPendingSubmissions(SubmissionError.Interrupted));
        return Task.WhenAll(SyncFolderAsync(), ResumeTranscriptions());
    }

    public void AddTag(string tag, Recording recording)
    {
        if (LibraryQueries.TagsAdding(tag, recording, AllTags) is { } tags) SetTags(tags, recording);
    }

    public void RemoveTag(string tag, Recording recording) =>
        SetTags([.. recording.Tags.Where(existing => existing != tag)], recording);

    private void SetTags(IReadOnlyList<string> tags, Recording recording)
    {
        if (recording.Id is not { } id) return;
        try
        {
            database.SetTags(tags, id);
        }
        catch (Exception error) when (AppDatabase.IsDatabaseError(error))
        {
            log.Write($"could not tag {recording.FileName}: {error.Message}");
        }
    }

    public Task ResumeTranscriptions()
    {
        IReadOnlyList<Recording> pending;
        try
        {
            pending = database.PendingTranscriptions();
        }
        catch (Exception error) when (AppDatabase.IsDatabaseError(error))
        {
            return Task.CompletedTask;
        }
        var resumed = new List<Task>();
        foreach (var recording in pending)
        {
            if (recording.Id is not { } id) continue;
            if (recording.TranscriptJobID is { } jobID && TranscriptionSettings() is { Provider: AIProvider.Digisensus } resolved)
            {
                if (StartJob(id, replacing: true) is not { } cancellation) continue;
                resumed.Add(PollJobAsync(jobID, recording, Client(resolved), recording.TranscriptJobPolls, summarizeAfter: null, cancellation));
            }
            else if (!Locked(() => transcriptionJobs.ContainsKey(id)))
            {
                TryDatabase(() => database.SetTranscriptStatus(TranscriptStatus.Failed, id));
                Change(() => transcriptionErrors[id] = Interrupted);
            }
        }
        return Task.WhenAll(resumed);
    }

    public string PathOf(Recording recording) => Path.Combine(Folder, recording.FileName);

    public long? RegisterProcessing(string file, DateTimeOffset startedAt, double duration, CallSource? call, string? notes = null)
    {
        var recording = new Recording
        {
            FileName = Path.GetFileName(file),
            StartedAt = startedAt,
            Duration = duration,
            SourceLabel = call?.Label,
            SourceBundleID = call?.BundleID,
            AutoStarted = call is not null,
            Format = RecordingFiles.FileExtension,
            SizeBytes = 0,
            Notes = notes,
            TranscriptStatus = TranscriptStatus.None,
            FileMissing = false,
        };
        try
        {
            if (database.SaveRecording(recording).Id is not { } id) return null;
            Change(() => processing[id] = Path.GetFileName(file));
            return id;
        }
        catch (Exception error) when (AppDatabase.IsDatabaseError(error))
        {
            log.Write($"could not index {Path.GetFileName(file)}: {error.Message}");
            return null;
        }
    }

    public Task FinishProcessing(long id, string file, double duration)
    {
        Change(() => processing.Remove(id));
        try
        {
            if (database.Recording(id) is null)
            {
                TryTrash(file);
                return Task.CompletedTask;
            }
            database.SetFile(RecordingFiles.Size(file), duration, id);
            var submission = SubmitNewCall(id);
            if (AI.AutoTranscribe && AI.Service != AIService.Off && TranscribesNewCallsByItself && TranscriptionSettings() is not null
                && database.Recording(id) is { } saved)
            {
                return Task.WhenAll(submission, TranscribeAsync(saved));
            }
            return submission;
        }
        catch (Exception error) when (AppDatabase.IsDatabaseError(error))
        {
            log.Write($"could not index {Path.GetFileName(file)}: {error.Message}");
        }
        return Task.CompletedTask;
    }

    public void AbandonProcessing(long id)
    {
        Change(() => processing.Remove(id));
        TryDatabase(() => database.DeleteRecording(id));
    }

    public Task TranscribeAsync(Recording recording, bool? summarizeAfter = null)
    {
        if (recording.Id is not { } id || Locked(() => transcribing.Contains(id) || processing.ContainsKey(id))) return Task.CompletedTask;
        if (AI.Service == AIService.Off)
        {
            Change(() => transcriptionErrors[id] = AIIsOff);
            return Task.CompletedTask;
        }
        if (FreeCallsNeedAnAnswer)
        {
            Change(() =>
            {
                transcriptionErrors.Remove(id);
                trialPrompt = new TrialPrompt(id);
            });
            return Task.CompletedTask;
        }
        if (TranscriptionSettings() is not { } resolved)
        {
            Change(() => transcriptionErrors[id] = SignInNeeded);
            return Task.CompletedTask;
        }
        if (resolved.Provider == AIProvider.Digisensus && Account.SpendingBlock is { } block)
        {
            Change(() => transcriptionErrors[id] = block);
            return Task.CompletedTask;
        }
        if (resolved.Provider == AIProvider.Digisensus) Account.NoteTrialCallChosen();
        if (StartJob(id, replacing: false) is not { } cancellation) return Task.CompletedTask;
        TryDatabase(() => database.SetTranscriptStatus(TranscriptStatus.Pending, id));

        var client = Client(resolved);
        var file = PathOf(recording);
        return resolved.Provider == AIProvider.Digisensus
            ? SubmitAndPollAsync(id, recording, client, file, summarizeAfter, cancellation)
            : TranscribeDirectlyAsync(id, recording, client, file, summarizeAfter, cancellation);
    }

    private async Task SubmitAndPollAsync(
        long id, Recording recording, TranscriptionClient client, string file, bool? summarizeAfter, CancellationToken cancellation)
    {
        try
        {
            var job = await client.SubmitAsync(file, cancellation);
            database.SetTranscriptJob(job.Id, time.GetUtcNow(), id);
            await PollJobAsync(job.Id, recording, client, 0, summarizeAfter, cancellation);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception error)
        {
            await FinishTranscription(id, recording, client.Settings, error);
        }
    }

    private async Task TranscribeDirectlyAsync(
        long id, Recording recording, TranscriptionClient client, string file, bool? summarizeAfter, CancellationToken cancellation)
    {
        try
        {
            var started = time.GetUtcNow();
            var result = await client.TranscribeAsync(file, cancellation);
            var summary = SaveTranscription(result, recording, client.Settings.Model, started, summarizeAfter);
            await FinishTranscription(id, recording, client.Settings, null);
            await summary;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception error)
        {
            await FinishTranscription(id, recording, client.Settings, error);
        }
    }

    private async Task PollJobAsync(
        string jobID, Recording recording, TranscriptionClient client, int startPolls, bool? summarizeAfter,
        CancellationToken cancellation)
    {
        if (recording.Id is not { } id) return;
        var started = recording.TranscriptJobStartedAt ?? time.GetUtcNow();
        var polls = startPolls;
        double? hint = null;
        while (TranscriptionClient.PollDelay(polls) is { } delay)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(Math.Max(delay, hint ?? 0)), time, cancellation);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            polls++;
            var counted = polls;
            TryDatabase(() => database.SetTranscriptJobPolls(counted, id));
            try
            {
                switch (await client.PollAsync(jobID, cancellation))
                {
                    case TranscriptionClient.Poll.Running running:
                        hint = running.WaitHint;
                        break;
                    case TranscriptionClient.Poll.Done done:
                        try
                        {
                            var result = await client.FinishAsync(done.Json, PathOf(recording), client.SubmitAndWaitAsync, cancellation);
                            var summary = SaveTranscription(result, recording, client.Settings.Model, started, summarizeAfter);
                            await FinishTranscription(id, recording, client.Settings, null);
                            await summary;
                        }
                        catch (OperationCanceledException)
                        {
                        }
                        catch (Exception error)
                        {
                            await FinishTranscription(id, recording, client.Settings, error);
                        }
                        return;
                    case TranscriptionClient.Poll.Failed failed:
                        await FinishTranscription(id, recording, client.Settings, TranscriptionError.Server(200, failed.Message));
                        return;
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (TranscriptionError error)
            {
                await FinishTranscription(id, recording, client.Settings, error);
                return;
            }
            catch (HttpRequestException error)
            {
                log.Write(string.Create(CultureInfo.InvariantCulture, $"poll of job {jobID} failed ({polls}): {Log.Describe(error)}"));
            }
        }
        await client.CancelAsync(jobID);
        await FinishTranscription(id, recording, client.Settings, TranscriptionError.Server(504, TookTooLong));
    }

    private Task SaveTranscription(TranscriptionResult result, Recording recording, string model, DateTimeOffset started, bool? summarizeAfter)
    {
        if (recording.Id is not { } id) return Task.CompletedTask;
        var segments = result.Turns.Select(turn => new TranscriptSegment
        {
            RecordingId = id,
            Channel = turn.Channel,
            Speaker = turn.Speaker,
            StartTime = turn.Start,
            EndTime = turn.End,
            Text = turn.Text,
        }).ToList();
        database.SaveTranscript(id, segments, result.Language, model);
        log.Write(string.Create(CultureInfo.InvariantCulture,
            $"transcribed {recording.FileName}: {segments.Count} turns in {(time.GetUtcNow() - started).TotalSeconds:F1} s"));
        return (summarizeAfter ?? AI.AutoSummarize) && AI.Service != AIService.Off && segments.Count > 0 && SummarySettings() is not null
            ? SummarizeAsync(recording)
            : Task.CompletedTask;
    }

    private Task FinishTranscription(long id, Recording recording, TranscriptionSettings used, Exception? error)
    {
        var trialEnded = error is TranscriptionError { Reason: TranscriptionError.Kind.TrialEnded };
        if (trialEnded)
        {
            var kept = recording.TranscriptStatus == TranscriptStatus.Done ? TranscriptStatus.Done : TranscriptStatus.None;
            TryDatabase(() => database.SetTranscriptStatus(kept, id));
        }
        else if (error is not null)
        {
            TryDatabase(() => database.SetTranscriptStatus(TranscriptStatus.Failed, id));
            log.Write($"transcription of {recording.FileName} failed: {Log.Describe(error)}");
        }
        var withAccount = error is null && used.Provider == AIProvider.Digisensus && Account.IsSignedIn;
        Change(() =>
        {
            if (error is null || trialEnded) transcriptionErrors.Remove(id);
            else transcriptionErrors[id] = error is TranscriptionError { Reason: TranscriptionError.Kind.Server, Status: 200 } failed ? failed.Detail : error.Message;
            if (withAccount) lastTranscribedWithAccount = id;
            transcribing.Remove(id);
            transcriptionJobs.Remove(id);
            transcriptRevision++;
        });
        if (trialEnded) FreeCallsRanOut(id);
        if (withAccount) TranscribedWithAccount?.Invoke(id);
        return used.Provider == AIProvider.Digisensus ? Account.RefreshAsync() : Task.CompletedTask;
    }

    private void FreeCallsRanOut(long id)
    {
        Account.EndTrial();
        Prompt(shown => shown ?? new TrialPrompt(id, IsAutomatic: true));
    }

    public Task SummarizeAsync(Recording recording)
    {
        if (recording.Id is not { } id || Locked(() => summarizing.Contains(id))) return Task.CompletedTask;
        var current = TryDatabase(() => database.Recording(id)) ?? recording;
        var segments = TryDatabase(() => database.Segments(id)) ?? [];
        if (segments.Count == 0)
        {
            Change(() => summaryErrors[id] = L.T("Transcribe the recording first; the summary is made from the transcript."));
            return Task.CompletedTask;
        }
        if (AI.Service == AIService.Off)
        {
            Change(() => summaryErrors[id] = AIIsOff);
            return Task.CompletedTask;
        }
        if (SummarySettings() is not { } resolved)
        {
            Change(() => summaryErrors[id] = SignInNeeded);
            return Task.CompletedTask;
        }
        if (resolved.Provider == AIProvider.Digisensus && Account.SpendingBlock is { } block)
        {
            Change(() => summaryErrors[id] = block);
            return Task.CompletedTask;
        }
        var started = false;
        Change(() =>
        {
            started = summarizing.Add(id);
            if (started) summaryErrors.Remove(id);
        });
        return started ? SummarizeAsync(id, current, segments, resolved, AllTags) : Task.CompletedTask;
    }

    private async Task SummarizeAsync(
        long id, Recording recording, IReadOnlyList<TranscriptSegment> segments, SummarySettings resolved, IReadOnlyList<string> knownTags)
    {
        var used = await WithSummaryModelAsync(resolved);
        var client = new SummaryClient(used, http, appVersion);
        try
        {
            var started = time.GetUtcNow();
            var result = await client.SummarizeAsync(segments, knownTags, recording.StartedAt,
                SummaryLanguage.Rule(SummaryLanguage.Chosen(settings), language),
                segment => recording.ExportLabel(segment, localized: false));
            database.SaveSummary(result, used.Model, id);
            Change(() => agreementRevision++);
            log.Write(string.Create(CultureInfo.InvariantCulture,
                $"summarised {recording.FileName} in {(time.GetUtcNow() - started).TotalSeconds:F1} s"));
        }
        catch (SummaryError error) when (error.Reason == SummaryError.Kind.TrialEnded)
        {
            FreeCallsRanOut(id);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            Change(() => summaryErrors[id] = error.Message);
            log.Write($"summary of {recording.FileName} failed: {Log.Describe(error)}");
        }
        Change(() => summarizing.Remove(id));
        if (used.Provider == AIProvider.Digisensus) await Account.RefreshAsync();
    }

    public async Task CheckSummaryConnectionAsync()
    {
        if (SummarySettings() is not { } resolved)
        {
            Change(() => summaryConnectionStatus = SignInNeeded);
            return;
        }
        Change(() => summaryConnectionStatus = L.T("Checking…"));
        var used = await WithSummaryModelAsync(resolved);
        var status = await new SummaryClient(used, http, appVersion).CheckConnectionAsync();
        if (SummarySettings()?.IsSameService(resolved) == true) Change(() => summaryConnectionStatus = status);
    }

    private async Task<SummarySettings> WithSummaryModelAsync(SummarySettings resolved)
    {
        if (resolved.Provider == AIProvider.Digisensus || resolved.Model.TrimWhitespaces().Length > 0) return resolved;
        var listed = await ModelList.FetchAsync(resolved, AIPurpose.Summary, http, appVersion);
        if (ModelList.LikelyChatModel(listed.Names) is not { } model) return resolved;
        log.Write($"summary model not set, using {model}");
        var saved = AI.Summary;
        if (saved.IsSameService(resolved) && saved.Model.Length == 0) AI.Summary = saved with { Model = model };
        return resolved with { Model = model };
    }

    public void Choose(AIPreset preset, AIPurpose purpose)
    {
        if (!AI.Choose(preset, purpose)) return;
        Change(() =>
        {
            if (purpose == AIPurpose.Transcription) connectionStatus = null;
            else summaryConnectionStatus = null;
        });
    }

    public async Task CheckConnectionAsync()
    {
        if (TranscriptionSettings() is not { } resolved)
        {
            Change(() => connectionStatus = SignInNeeded);
            return;
        }
        Change(() => connectionStatus = L.T("Checking…"));
        var status = await Client(resolved).CheckConnectionAsync();
        if (TranscriptionSettings()?.IsSameService(resolved) == true) Change(() => connectionStatus = status);
    }

    public TranscriptionSettings? TranscriptionSettings()
    {
        var saved = AI.Transcription;
        if (saved.Provider != AIProvider.Digisensus) return saved;
        if (Account.DeviceToken is not { } token) return null;
        return saved with
        {
            Server = Account.Server.OriginalString,
            ApiKey = token,
            Model = Account.Model("transcription", fallback: "whisper-lt"),
        };
    }

    public SummarySettings? SummarySettings()
    {
        var saved = AI.Summary;
        if (saved.Provider != AIProvider.Digisensus) return saved;
        if (Account.DeviceToken is not { } token) return null;
        return saved with
        {
            Server = Account.Server.OriginalString,
            ApiKey = token,
            Model = Account.Model("chat", fallback: "chat-lt"),
        };
    }

    public Task SyncFolderAsync()
    {
        var processingFiles = Locked(() => processing.Values.ToHashSet(StringComparer.Ordinal));
        return Task.Run(() =>
        {
            string[] files;
            try
            {
                files = Directory.GetFiles(Folder);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return;
            }
            var recorded = files.Where(RecordingFiles.IsRecording).ToList();
            try
            {
                var known = database.KnownFileNames();
                foreach (var file in recorded.Where(file => !known.Contains(Path.GetFileName(file))))
                {
                    database.SaveRecording(RecordingFiles.Describe(file, audio, time));
                    RecordingFiles.RemoveNotes(file);
                }
                var present = recorded.Select(file => Path.GetFileName(file)).ToHashSet(StringComparer.Ordinal);
                present.UnionWith(processingFiles);
                database.MarkMissing(present);
            }
            catch (Exception error) when (AppDatabase.IsDatabaseError(error))
            {
                log.Write($"folder sync failed: {error.Message}");
            }
        });
    }

    public Task ReindexAsync(IReadOnlyList<string> files) =>
        Task.Run(() =>
        {
            foreach (var file in files)
            {
                try
                {
                    database.SaveRecording(RecordingFiles.Describe(file, audio, time));
                    RecordingFiles.RemoveNotes(file);
                }
                catch (Exception error) when (AppDatabase.IsDatabaseError(error))
                {
                    log.Write($"could not reindex {Path.GetFileName(file)}: {error.Message}");
                }
            }
        });

    public Recording? Recording(long id) => TryDatabase(() => database.Recording(id));

    public Recording? Recording(string fileName) => TryDatabase(() => database.Recording(fileName));

    public IReadOnlyList<TranscriptSegment> Segments(Recording recording) =>
        recording.Id is { } id ? TryDatabase(() => database.Segments(id)) ?? [] : [];

    public IReadOnlyList<Agreement> Agreements(Recording recording) =>
        recording.Id is { } id
            ? [.. (TryDatabase(() => database.Agreements(id)) ?? []).Where(agreement => agreement.Status != AgreementStatus.Dismissed)]
            : [];

    public void AddToCalendar(Agreement agreement, Recording recording, CalendarDestination destination)
    {
        if (agreement.Id is not { } id) return;
        Change(() => agreementErrors.Remove(id));
        try
        {
            calendarWriter.Add(agreement, recording, destination);
            database.SaveAgreement(agreement with { Status = AgreementStatus.Added });
            log.Write($"added an agreement of {recording.FileName} to {destination.RawValue()}");
        }
        catch (Exception error) when (error is CalendarWriteError or IOException or UnauthorizedAccessException || AppDatabase.IsDatabaseError(error))
        {
            Change(() => agreementErrors[id] = error.Message);
            log.Write($"could not add an agreement of {recording.FileName} to {destination.RawValue()}: {Log.Describe(error)}");
        }
        Change(() => agreementRevision++);
    }

    public void SetSpeakerName(string name, int number, Recording recording)
    {
        if (recording.Id is not { } id) return;
        try
        {
            database.SetSpeakerName(Speaker.CleanName(name), number, id);
        }
        catch (Exception error) when (AppDatabase.IsDatabaseError(error))
        {
            log.Write($"could not name a speaker of {recording.FileName}: {error.Message}");
        }
    }

    public void SetAction(int index, bool done, Recording recording)
    {
        if (recording.Id is not { } id) return;
        try
        {
            database.SetAction(index, done, id);
        }
        catch (Exception error) when (AppDatabase.IsDatabaseError(error))
        {
            log.Write($"could not update an action item of {recording.FileName}: {error.Message}");
        }
    }

    public void Dismiss(Agreement agreement)
    {
        try
        {
            database.SaveAgreement(agreement with { Status = AgreementStatus.Dismissed });
        }
        catch (Exception error) when (AppDatabase.IsDatabaseError(error))
        {
            log.Write($"could not dismiss an agreement: {error.Message}");
        }
        Change(() => agreementRevision++);
    }

    public IReadOnlyList<TranscriptSearchHit> SearchTranscripts(string query, int limit) =>
        TryDatabase(() => database.SearchTranscripts(query, limit)) ?? [];

    public IReadOnlyList<SearchResult> SearchResults(string searchText, IReadOnlySet<string> sourceFilter, IReadOnlySet<string> tagFilter)
    {
        var query = searchText.TrimWhitespaces();
        var hits = query.Length == 0 ? [] : SearchTranscripts(query, limit: 50);
        return LibraryQueries.SearchResults(searchText, LibraryQueries.Filtered(Recordings, sourceFilter, tagFilter), hits);
    }

    public TranscriptExport TranscriptExport(Recording recording) =>
        new(recording, Segments(recording)) { Agreements = Agreements(recording) };

    public void Save(Recording recording)
    {
        if (recording.Id is not { } id) return;
        try
        {
            database.SetTitleAndNotes(recording.Title, recording.Notes, id);
        }
        catch (Exception error) when (AppDatabase.IsDatabaseError(error))
        {
            log.Write($"could not save {recording.FileName}: {error.Message}");
        }
    }

    public Task TrashAsync(Recording recording)
    {
        if (recording.Id is not { } id) return Task.CompletedTask;
        Change(() =>
        {
            if (transcriptionJobs.Remove(id, out var job)) job.Cancel();
            transcribing.Remove(id);
        });
        CancelSubmission(id);
        var cancelled = recording.TranscriptJobID is { } jobID && TranscriptionSettings() is { Provider: AIProvider.Digisensus } resolved
            ? Client(resolved).CancelAsync(jobID)
            : Task.CompletedTask;
        try
        {
            var file = PathOf(recording);
            if (File.Exists(file)) trash.Trash(file);
            database.DeleteRecording(id);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException || AppDatabase.IsDatabaseError(error))
        {
            log.Write($"could not trash {recording.FileName}: {error.Message}");
        }
        return cancelled;
    }

    private TranscriptionClient Client(TranscriptionSettings resolved) => new(resolved, http, appVersion, audio, log, time);

    private CancellationToken? StartJob(long id, bool replacing)
    {
        var job = new CancellationTokenSource();
        var started = false;
        Change(() =>
        {
            if (!replacing && (transcribing.Contains(id) || processing.ContainsKey(id))) return;
            if (transcriptionJobs.Remove(id, out var previous)) previous.Cancel();
            transcriptionJobs[id] = job;
            transcribing.Add(id);
            if (!replacing) transcriptionErrors.Remove(id);
            started = true;
        });
        return started ? job.Token : null;
    }

    private void TryTrash(string file)
    {
        try
        {
            if (File.Exists(file)) trash.Trash(file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    private void ReloadRecordings()
    {
        if (TryDatabase(database.Recordings) is not { } loaded) return;
        Change(() => recordings = loaded);
    }

    private static T? TryDatabase<T>(Func<T?> read) where T : class
    {
        try
        {
            return read();
        }
        catch (Exception error) when (AppDatabase.IsDatabaseError(error))
        {
            return null;
        }
    }

    private static void TryDatabase(Action write)
    {
        try
        {
            write();
        }
        catch (Exception error) when (AppDatabase.IsDatabaseError(error))
        {
        }
    }

    private T Locked<T>(Func<T> read)
    {
        lock (gate) return read();
    }

    private void Change(Action change)
    {
        lock (gate) change();
        Changed?.Invoke();
    }
}
