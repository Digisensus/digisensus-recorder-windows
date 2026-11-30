namespace DigisensusRecorder.Core.Tests;

public sealed class LibraryTrialTests : IDisposable
{
    private const string Config = """{"tos_version":"2026-11-23","trial":{"available":true,"calls":3,"audio_seconds":10800}}""";
    private const string Fresh = """{"calls":3,"calls_used":0,"audio_seconds":10800,"audio_seconds_used":0,"ended":false}""";
    private const string Ended = """{"error":{"code":"trial_ended","message":"The free calls on this computer are used up."}}""";
    private const string Dialogue = """{"language":"lt","dialogue":[{"speaker":"speaker_0","start":0,"end":2,"text":"Labas"},{"speaker":"agent","start":2,"end":3,"text":"Sveiki"}]}""";
    private const string Summary = """{"choices":[{"message":{"content":"{\"topic\":\"Pricing\",\"headline\":\"They agreed a price.\",\"summary\":\"They agreed a price.\"}"}}]}""";

    private readonly World world = new();
    private readonly string folder = Path.Combine(Path.GetTempPath(), $"dsrec-trial-tests-{Guid.NewGuid()}");
    private readonly AppDatabase database = AppDatabase.InMemory();
    private readonly AISettings ai;
    private Func<SentRequest, Answer?> jobs = _ => null;
    private int calls;

    public LibraryTrialTests()
    {
        Directory.CreateDirectory(folder);
        ai = new AISettings(world.Settings, world.Secrets);
        world.Network.Route(request => jobs(request) ?? request.Url.AbsolutePath switch
        {
            "/v1/auth/config" => new Answer(200, Config),
            "/v1/trial" => new Answer(201, $$$"""{"api_token":"drk_trial","trial":{{{Fresh}}}}"""),
            "/v1/account" => new Answer(200, $$$"""{"email":"","tier":"","trial":{{{Fresh}}}}"""),
            "/v1/models" => new Answer(200, """{"data":[{"id":"whisper-100","kind":"transcription"},{"id":"chat-100","kind":"chat"}]}"""),
            "/v1/audio/transcriptions/jobs" => new Answer(202, """{"id":"job-1"}"""),
            "/v1/audio/transcriptions/jobs/job-1" => new Answer(200, Dialogue),
            "/v1/chat/completions" => new Answer(200, Summary),
            _ => null,
        });
    }

    public void Dispose()
    {
        database.Dispose();
        world.Dispose();
        Directory.Delete(folder, recursive: true);
    }

    private LibraryStore Library(bool signedIn = false)
    {
        if (signedIn)
        {
            world.Secrets.Set(world.Account().TokenAccount, "drk_test");
            world.Settings.Set(DigisensusAccount.EmailKey, "user@example.com");
        }
        return new LibraryStore(folder, database, ai, world.Account(), world.Language, world.Settings, world.Http, world.AppVersion,
            world.Audio, new RememberingTrash(), new RememberingOpener(), world.Log, world.Time);
    }

    private Recording Call(TranscriptStatus status = TranscriptStatus.None, bool fileMissing = false)
    {
        var name = $"rec-2026-11-30_10-00-{++calls:00}.ogg";
        File.WriteAllText(Path.Combine(folder, name), "OggS");
        var saved = database.SaveRecording(new Recording
        {
            FileName = name, StartedAt = world.Time.GetUtcNow().AddMinutes(calls), Format = "ogg", TranscriptStatus = status, FileMissing = fileMissing,
        });
        return saved;
    }

    private int Sent(string path) => world.Network.Requests.Count(request => request.Url.AbsolutePath == path);

    [Fact]
    public async Task AnOfferedTrialAsksBeforeACallIsSent()
    {
        using var library = Library();
        var recording = Call();
        var id = recording.RowID;
        Assert.Null(library.TrialStatus);
        Assert.False(library.OffersFreeTranscript);

        await library.Account.LoadTrialOfferAsync();
        Assert.Equal(new TrialStatus.Offer(1), library.TrialStatus);
        Assert.True(library.OffersFreeTranscript);
        Assert.False(library.TranscribesNewCallsByItself);

        var changes = 0;
        library.Changed += () => changes++;
        await library.TranscribeAsync(recording, summarizeAfter: true);
        Assert.Equal(new TrialPrompt(id), library.TrialPrompt);
        Assert.True(changes > 0 && library.TranscriptionErrors.Count == 0 && library.Transcribing.Count == 0);
        Assert.Equal(0, Sent("/v1/audio/transcriptions/jobs"));
        Assert.Equal(TranscriptStatus.None, library.Recording(id)?.TranscriptStatus);

        changes = 0;
        library.TrialPrompt = new TrialPrompt(id);
        Assert.Equal(0, changes);
        library.TrialPrompt = null;
        Assert.True(changes == 1 && library.TrialPrompt is null);

        ai.Service = AIService.Off;
        Assert.Equal(new TrialStatus.Offer(1), library.TrialStatus);
        await library.TranscribeAsync(recording);
        Assert.Equal("Transcription is off. Choose a service in Settings › Transcription & AI.", library.TranscriptionErrors[id]);
        Assert.Null(library.TrialPrompt);
        library.UseDigisensus();
        Assert.Equal(AIService.Digisensus, ai.Service);

        ai.Service = AIService.Own;
        Assert.Null(library.TrialStatus);
        Assert.True(library.TranscribesNewCallsByItself);
    }

    [Fact]
    public async Task TheFirstTrialCallWaitsForAClickAndTheNextOnesFollowTheAutomaticSetting()
    {
        using var library = Library();
        Assert.Equal(new TrialStart.Started(), await library.Account.StartTrialAsync());
        Assert.Equal(new TrialStatus.Running(3, 3), library.TrialStatus);
        Assert.False(library.OffersFreeTranscript);

        var first = Path.Combine(folder, "rec-2026-11-30_09-00-00.ogg");
        File.WriteAllText(first, "OggS");
        var id = Assert.NotNull(library.RegisterProcessing(first, world.Time.GetUtcNow(), 12, null));
        await library.FinishProcessing(id, first, 12);
        Assert.Equal(TranscriptStatus.None, library.Recording(id)?.TranscriptStatus);
        Assert.Equal(0, Sent("/v1/audio/transcriptions/jobs"));
        Assert.Equal(1, library.CallsWaitingForTranscript);
        Assert.Null(library.TrialPrompt);

        await library.TranscribeAsync(Assert.IsType<Recording>(library.Recording(id)), summarizeAfter: true);
        var transcribed = Assert.IsType<Recording>(library.Recording(id));
        Assert.True(transcribed is { TranscriptStatus: TranscriptStatus.Done, TranscriptModel: "whisper-100", SummaryShort: "They agreed a price." });
        Assert.Equal("Bearer drk_trial", world.Network.Requests.First(request => request.Url.AbsolutePath == "/v1/audio/transcriptions/jobs").Header("Authorization"));
        Assert.True(library.TranscribesNewCallsByItself);
        Assert.Null(library.LastTranscribedWithAccount);
        Assert.Equal(0, library.CallsWaitingForTranscript);

        var second = Path.Combine(folder, "rec-2026-11-30_09-30-00.ogg");
        File.WriteAllText(second, "OggS");
        var next = Assert.NotNull(library.RegisterProcessing(second, world.Time.GetUtcNow(), 12, null));
        await library.FinishProcessing(next, second, 12);
        Assert.Equal(TranscriptStatus.Done, library.Recording(next)?.TranscriptStatus);
        Assert.Equal(2, Sent("/v1/audio/transcriptions/jobs"));
    }

    [Fact]
    public async Task ATrialThatRanOutLeavesTheCallAsItWasAndAsksToSignIn()
    {
        using var library = Library();
        await library.Account.StartTrialAsync();
        var recording = Call();
        var id = recording.RowID;
        jobs = request => request.Url.AbsolutePath == "/v1/audio/transcriptions/jobs" ? new Answer(402, Ended) : null;

        await library.TranscribeAsync(recording, summarizeAfter: true);
        Assert.Equal(TranscriptStatus.None, library.Recording(id)?.TranscriptStatus);
        Assert.True(library.TranscriptionErrors.Count == 0 && library.Transcribing.Count == 0);
        Assert.True(library.Account.TrialHasEnded && !library.Account.TrialIsRunning);
        Assert.Equal(new TrialPrompt(id, IsAutomatic: true), library.TrialPrompt);
        Assert.Equal(new TrialStatus.Ended(), library.TrialStatus);
        Assert.True(library.OffersFreeTranscript);
        Assert.DoesNotContain(world.Log.Lines, line => line.StartsWith("transcription of "));

        library.TrialPrompt = null;
        var sent = Sent("/v1/audio/transcriptions/jobs");
        await library.TranscribeAsync(recording);
        Assert.Equal(new TrialPrompt(id), library.TrialPrompt);
        Assert.Equal(sent, Sent("/v1/audio/transcriptions/jobs"));

        ai.Service = AIService.Off;
        Assert.Equal(new TrialStatus.Ended(), library.TrialStatus);
    }

    [Fact]
    public async Task ATrialThatRunsOutAtTheSummaryKeepsTheTranscript()
    {
        using var library = Library();
        await library.Account.StartTrialAsync();
        var recording = Call();
        var id = recording.RowID;
        jobs = request => request.Url.AbsolutePath == "/v1/chat/completions" ? new Answer(402, Ended) : null;

        await library.TranscribeAsync(recording, summarizeAfter: true);
        var kept = Assert.IsType<Recording>(library.Recording(id));
        Assert.True(kept is { TranscriptStatus: TranscriptStatus.Done, SummaryShort: null });
        Assert.True(library.SummaryErrors.Count == 0 && library.Summarizing.Count == 0);
        Assert.True(library.Account.TrialHasEnded);
        Assert.Equal(new TrialPrompt(id, IsAutomatic: true), library.TrialPrompt);

        jobs = request => request.Url.AbsolutePath == "/v1/audio/transcriptions/jobs" ? new Answer(402, Ended) : null;
        library.Account.NoteTrialCallChosen();
        Assert.False(library.TranscribesNewCallsByItself);
    }

    [Fact]
    public async Task ARetranscriptionRefusedByTheTrialKeepsTheOldTranscript()
    {
        using var library = Library();
        await library.Account.StartTrialAsync();
        var recording = Call(TranscriptStatus.Done);
        jobs = request => request.Url.AbsolutePath == "/v1/audio/transcriptions/jobs/job-1" ? new Answer(402, Ended) : null;
        await library.TranscribeAsync(recording);
        Assert.True(library.Recording(recording.RowID) is { TranscriptStatus: TranscriptStatus.Done, TranscriptJobID: null });
        Assert.True(library.Account.TrialHasEnded);
    }

    [Fact]
    public async Task TheOfferComesUpByItselfOnceThereIsACallWaiting()
    {
        using var library = Library();
        await library.Account.LoadTrialOfferAsync();
        library.PromptForFreeCalls(isRecording: false, isOnboarding: false);
        Assert.Null(library.TrialPrompt);

        var done = Call(TranscriptStatus.Done);
        Call(fileMissing: true);
        library.PromptForFreeCalls(isRecording: false, isOnboarding: false, savedFile: done.FileName);
        Assert.Null(library.TrialPrompt);
        Assert.Equal(0, library.CallsWaitingForTranscript);

        var waiting = Call();
        var failed = Call(TranscriptStatus.Failed);
        Assert.Equal(2, library.CallsWaitingForTranscript);
        Assert.Equal("2 calls waiting for a transcript", library.TrialStatus?.Title);
        library.PromptForFreeCalls(isRecording: true, isOnboarding: false);
        library.PromptForFreeCalls(isRecording: false, isOnboarding: true);
        Assert.Null(library.TrialPrompt);

        var changes = 0;
        library.Changed += () => changes++;
        library.PromptForFreeCalls(isRecording: false, isOnboarding: false);
        Assert.Equal(new TrialPrompt(IsAutomatic: true), library.TrialPrompt);
        Assert.Equal(1, changes);
        library.PromptForFreeCalls(isRecording: false, isOnboarding: false);
        library.PromptForFreeCalls(isRecording: false, isOnboarding: false, savedFile: done.FileName);
        Assert.Equal(1, changes);
        library.PromptForFreeCalls(isRecording: false, isOnboarding: false, savedFile: Path.Combine(folder, waiting.FileName));
        Assert.Equal(new TrialPrompt(waiting.Id, IsAutomatic: true), library.TrialPrompt);

        library.TrialPrompt = new TrialPrompt();
        library.PromptForFreeCalls(isRecording: false, isOnboarding: false, savedFile: failed.FileName);
        Assert.Equal(new TrialPrompt(), library.TrialPrompt);

        library.TrialPrompt = null;
        library.PromptForFreeCalls(isRecording: false, isOnboarding: false, savedFile: failed.FileName);
        Assert.Equal(new TrialPrompt(failed.Id, IsAutomatic: true), library.TrialPrompt);

        library.TrialPrompt = null;
        TrialOffer.MarkDismissed(afterTheEnd: false, world.Settings);
        library.PromptForFreeCalls(isRecording: false, isOnboarding: false, savedFile: waiting.FileName);
        Assert.Null(library.TrialPrompt);
        Assert.True(library.OffersFreeTranscript);
    }

    [Fact]
    public async Task TheEndOfTheTrialIsAnnouncedOnce()
    {
        using var library = Library();
        await library.Account.StartTrialAsync();
        Call();
        library.PromptForFreeCalls(isRecording: false, isOnboarding: false);
        Assert.Null(library.TrialPrompt);

        library.Account.EndTrial();
        library.PromptForFreeCalls(isRecording: true, isOnboarding: false);
        library.PromptForFreeCalls(isRecording: false, isOnboarding: true);
        Assert.Null(library.TrialPrompt);
        library.PromptForFreeCalls(isRecording: false, isOnboarding: false);
        Assert.Equal(new TrialPrompt(IsAutomatic: true), library.TrialPrompt);

        library.TrialPrompt = null;
        TrialOffer.MarkDismissed(afterTheEnd: true, world.Settings);
        library.PromptForFreeCalls(isRecording: false, isOnboarding: false);
        Assert.Null(library.TrialPrompt);
    }

    [Fact]
    public async Task ATranscriptMadeWithAnAccountIsRemembered()
    {
        jobs = request => request.Url.AbsolutePath == "/v1/account"
            ? new Answer(200, """{"email":"user@example.com","tier":"free","free_d":1,"daily_free_d":3}""")
            : null;
        using var library = Library(signedIn: true);
        Assert.Null(library.TrialStatus);
        Assert.True(library.TranscribesNewCallsByItself);
        var remembered = new List<long>();
        library.TranscribedWithAccount += remembered.Add;
        var recording = Call();
        await library.TranscribeAsync(recording, summarizeAfter: false);
        await library.TranscribeAsync(Assert.IsType<Recording>(library.Recording(recording.RowID)), summarizeAfter: false);
        Assert.Equal(recording.Id, library.LastTranscribedWithAccount);
        Assert.Equal([recording.RowID, recording.RowID], remembered);
        Assert.Null(library.TrialPrompt);

        jobs = request => request.Url.AbsolutePath == "/v1/audio/transcriptions/jobs" ? new Answer(500, "{}") : null;
        await library.TranscribeAsync(Call(), summarizeAfter: false);
        Assert.Equal(2, remembered.Count);
    }
}
