using System.Text;

namespace DigisensusRecorder.Core.Tests;

public sealed class LibraryStoreTests : IDisposable
{
    private const string Summary = """{"choices":[{"message":{"content":"{\"topic\":\"Pricing\",\"headline\":\"They agreed a price.\",\"summary\":\"They agreed a price.\",\"tags\":[\"Clients\"],\"speakers\":{\"Them\":\"Anna\"},\"actions\":[{\"text\":\"Send the offer\",\"owner\":\"you\"}],\"agreements\":[{\"title\":\"Follow-up\",\"date\":\"2099-01-05\",\"time\":\"10:00\"}]}"}}]}""";

    private readonly World world = new();
    private readonly string folder = Path.Combine(Path.GetTempPath(), $"dsrec-core-tests-{Guid.NewGuid()}");
    private readonly AppDatabase database = AppDatabase.InMemory();
    private readonly RememberingTrash trash = new();
    private readonly RememberingOpener opener = new();
    private readonly AISettings ai;

    public LibraryStoreTests()
    {
        Directory.CreateDirectory(folder);
        ai = new AISettings(world.Settings, world.Secrets);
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
            world.Audio, trash, opener, world.Log, world.Time);
    }

    private string RecordingFile(string name = "rec-2026-10-25_09-21-41-Meet.ogg")
    {
        var file = Path.Combine(folder, name);
        File.WriteAllText(file, "OggS");
        return file;
    }

    private void UseOwnServer()
    {
        ai.Service = AIService.Own;
        ai.Transcription = ai.Transcription with { Preset = "other", Server = "https://speech.example/v1", Model = "whisper-1", ApiKey = "key" };
        ai.Summary = ai.Summary with { Preset = "other", Server = "https://speech.example/v1", Model = "" };
    }

    [Fact]
    public async Task AFinishedRecordingIsTranscribedAndSummarisedByTheOwnServer()
    {
        UseOwnServer();
        world.Network.Route(request => request.Url.AbsolutePath switch
        {
            "/v1/audio/transcriptions" => Encoding.UTF8.GetString(request.Body).Contains("channel 0")
                ? new Answer(200, """{"text":"Labas","language":"lt","segments":[{"start":1,"end":2,"text":"Labas, čia Anna"},{"start":9,"end":10,"text":"noise","no_speech_prob":0.95}]}""")
                : new Answer(200, """{"text":"Sveiki","duration":4}"""),
            "/v1/models" => new Answer(200, """{"data":[{"id":"models/bge-m3"},{"id":"models/llama3.2-instruct"}]}"""),
            "/v1/chat/completions" => new Answer(200, Summary),
            _ => null,
        });
        using var library = Library();
        var changes = 0;
        library.Changed += () => changes++;
        var file = RecordingFile();
        var startedAt = new DateTimeOffset(2026, 10, 25, 7, 21, 41, TimeSpan.Zero);

        var id = Assert.NotNull(library.RegisterProcessing(file, startedAt, 12, new CallSource("Meet", "com.google.Chrome"), notes: "Ask about price"));
        Assert.Equal(Path.GetFileName(file), library.Processing[id]);
        await library.TranscribeAsync(Assert.IsType<Recording>(library.Recording(id)));
        Assert.Empty(world.Network.Requests);

        await library.FinishProcessing(id, file, 14.5);

        var recording = Assert.IsType<Recording>(library.Recording(id));
        Assert.Equal(recording, Assert.Single(library.Recordings));
        Assert.True(recording is { TranscriptStatus: TranscriptStatus.Done, TranscriptLanguage: "lt", TranscriptModel: "whisper-1", Duration: 14.5, SizeBytes: 4 });
        Assert.True(recording is { SourceLabel: "Meet", SourceBundleID: "com.google.Chrome", AutoStarted: true, Notes: "Ask about price", Format: "ogg" });
        Assert.True(recording is { SummaryTopic: "Pricing", SummaryShort: "They agreed a price.", SummaryModel: "llama3.2-instruct" });
        Assert.Equal(["Clients"], recording.Tags);
        Assert.Equal([new ActionItem("Send the offer", Owner.You)], recording.SummaryActions);
        Assert.Equal(["Sveiki", "Labas, čia Anna"], library.Segments(recording).Select(segment => segment.Text));
        Assert.Equal([TranscriptChannel.Me, TranscriptChannel.Them], library.Segments(recording).Select(segment => segment.Channel));
        Assert.Equal("llama3.2-instruct", ai.Summary.Model);
        Assert.True(library.Transcribing.Count == 0 && library.Summarizing.Count == 0 && library.Processing.Count == 0);
        Assert.True(library.TranscriptionErrors.Count == 0 && library.SummaryErrors.Count == 0);
        Assert.True(library.TranscriptRevision == 1 && library.AgreementRevision == 1 && changes > 5);
        Assert.Contains(world.Log.Lines, line => line.StartsWith($"transcribed {recording.FileName}: 2 turns in "));
        Assert.Contains("summary model not set, using llama3.2-instruct", world.Log.Lines);

        var asked = world.Network.Requests.Single(request => request.Url.AbsolutePath == "/v1/chat/completions");
        Assert.Contains("[0:00] Me: Sveiki\\n[0:01] Them: Labas, čia Anna", Encoding.UTF8.GetString(asked.Body));
        Assert.Contains("Write every text value in English, whatever language the call is in.", Encoding.UTF8.GetString(asked.Body));

        var agreement = Assert.Single(library.Agreements(recording));
        library.AddToCalendar(agreement, recording, CalendarDestination.Google);
        Assert.StartsWith("https://calendar.google.com/calendar/render?action=TEMPLATE&text=Follow-up&dates=", Assert.Single(opener.Links));
        Assert.Equal(AgreementStatus.Added, Assert.Single(library.Agreements(recording)).Status);
        library.Dismiss(Assert.Single(library.Agreements(recording)));
        Assert.Empty(library.Agreements(recording));
        Assert.Equal(3, library.AgreementRevision);

        library.SetAction(0, true, recording);
        library.SetSpeakerName("  Ona  ", 0, recording);
        library.Save(recording with { Title = "Kainos", Notes = null });
        library.AddTag(" clients ", recording);
        library.AddTag("Urgent", recording);
        var edited = Assert.IsType<Recording>(library.Recording(recording.FileName));
        Assert.True(edited.SummaryActions?[0].Done == true && edited.Title == "Kainos" && edited.Notes is null);
        Assert.Equal(["Clients", "Urgent"], edited.Tags);
        Assert.Equal(["Clients", "Urgent"], library.AllTags);
        library.RemoveTag("Clients", edited);
        Assert.Equal(["Urgent"], library.AllTags);

        var export = library.TranscriptExport(Assert.IsType<Recording>(library.Recording(id)));
        Assert.StartsWith("Kainos\n", export.Render(TranscriptFormat.Text));
        Assert.Equal([new SearchResult(library.Recordings[0], "«Labas», čia Anna")],
            library.SearchResults(" labas ", new HashSet<string>(), new HashSet<string>()));
        Assert.Single(library.SearchResults("kainos urgent", new HashSet<string> { "Meet" }, new HashSet<string>()));
        Assert.Empty(library.SearchResults("kainos", new HashSet<string> { "Zoom" }, new HashSet<string>()));

        await library.TrashAsync(library.Recordings[0]);
        Assert.True(library.Recordings.Count == 0 && !File.Exists(file));
        Assert.Equal([file], trash.Trashed);
    }

    [Fact]
    public async Task DigisensusJobsAreSubmittedPolledAndRefreshTheAccount()
    {
        var polls = 0;
        world.Network.Route(request => request.Url.AbsolutePath switch
        {
            "/v1/audio/transcriptions/jobs" => new Answer(202, """{"id":"job-1","status":"running","poll_interval":10}"""),
            "/v1/audio/transcriptions/jobs/job-1" => ++polls switch
            {
                1 => new Answer(202, """{"poll_interval":25}"""),
                2 => new Answer(502, "bad gateway"),
                _ => new Answer(200, """{"language":"lt","dialogue":[{"speaker":"speaker_0","start":0,"end":2,"text":"Labas"},{"speaker":"agent","start":2,"end":3,"text":"Sveiki"}]}"""),
            },
            "/v1/chat/completions" => new Answer(200, Summary),
            "/v1/account" => new Answer(200, """{"email":"user@example.com","tier":"free","free_d":1}"""),
            "/v1/models" => new Answer(200, """{"data":[{"id":"parakeet-lt","kind":"transcription"},{"id":"chat-lt-2","kind":"chat"}]}"""),
            _ => null,
        });
        using var library = Library(signedIn: true);
        var file = RecordingFile();
        var id = Assert.NotNull(library.RegisterProcessing(file, DateTimeOffset.UtcNow, 12, null));
        await library.FinishProcessing(id, file, 12);

        var recording = Assert.IsType<Recording>(library.Recording(id));
        Assert.True(recording is { TranscriptStatus: TranscriptStatus.Done, TranscriptJobID: null, TranscriptModel: "whisper-lt", SummaryModel: "chat-lt" });
        Assert.True(recording is { AutoStarted: false, SourceLabel: null });
        Assert.Equal([new Speaker(0, "Anna", false)], recording.Speakers);
        Assert.Equal([10, 25, 10], world.Time.Waits.Select(wait => wait.TotalSeconds));
        Assert.Equal("parakeet-lt", library.TranscriptionSettings()?.Model);
        Assert.Equal(new SummarySettings { Server = "https://recorder.example", ApiKey = "drk_test", Model = "chat-lt-2" }, library.SummarySettings());
        Assert.Equal(1, library.Account.Balance?.Free);
        var submitted = world.Network.Requests[0];
        Assert.True(submitted.Header("Authorization") == "Bearer drk_test" && submitted.Header("X-App-Build") == "115");
        Assert.Contains("name=\"model\"\r\n\r\nwhisper-lt\r\n", Encoding.UTF8.GetString(submitted.Body));
        Assert.Contains("job job-1 poll answered 502, trying again", world.Log.Lines);
    }

    [Fact]
    public async Task FailuresAreExplainedAndKeptWithTheRecording()
    {
        using var library = Library(signedIn: true);
        var id = Assert.NotNull(database.SaveRecording(new Recording { FileName = Path.GetFileName(RecordingFile()), StartedAt = DateTimeOffset.UtcNow, Format = "ogg" }).Id);
        var recording = Assert.IsType<Recording>(library.Recording(id));

        await library.SummarizeAsync(recording);
        Assert.Equal("Transcribe the recording first; the summary is made from the transcript.", library.SummaryErrors[id]);

        world.Network.Route(request => request.Url.AbsolutePath switch
        {
            "/v1/audio/transcriptions/jobs" => new Answer(202, """{"id":"job-9"}"""),
            "/v1/audio/transcriptions/jobs/job-9" => new Answer(200, """{"status":"failed","error":{"message":"The recording has no speech."}}"""),
            _ => new Answer(404, "{}"),
        });
        await library.TranscribeAsync(recording);
        Assert.Equal("The recording has no speech.", library.TranscriptionErrors[id]);
        Assert.Equal(TranscriptStatus.Failed, library.Recording(id)?.TranscriptStatus);
        Assert.True(library.Transcribing.Count == 0 && library.TranscriptRevision == 1);

        world.Network.Route(request => request.Url.AbsolutePath == "/v1/audio/transcriptions/jobs"
            ? new Answer(402, """{"error":{"message":"Today's free Digisensus credit is used up."}}""")
            : new Answer(404, "{}"));
        await library.TranscribeAsync(recording);
        Assert.Equal("Today's free Digisensus credit is used up.", library.TranscriptionErrors[id]);

        ai.Service = AIService.Off;
        await library.TranscribeAsync(recording);
        Assert.Equal("Transcription is off. Choose a service in Settings › Transcription & AI.", library.TranscriptionErrors[id]);

        ai.Service = AIService.Digisensus;
        await library.Account.SignOutAsync();
        await library.TranscribeAsync(recording);
        Assert.Equal("Sign in to Digisensus in Settings › Transcription & AI, or choose Local & Cloud API.", library.TranscriptionErrors[id]);
        Assert.Null(library.TranscriptionSettings());
        await library.CheckConnectionAsync();
        await library.CheckSummaryConnectionAsync();
        Assert.Equal(library.TranscriptionErrors[id], library.ConnectionStatus);
        Assert.Equal(library.ConnectionStatus, library.SummaryConnectionStatus);
    }

    [Fact]
    public async Task InterruptedJobsAreResumedOrMarkedAtLaunch()
    {
        var file = Path.GetFileName(RecordingFile());
        var resumed = Assert.NotNull(database.SaveRecording(new Recording { FileName = file, StartedAt = DateTimeOffset.UtcNow, Format = "ogg" }).Id);
        var lost = Assert.NotNull(database.SaveRecording(new Recording { FileName = "rec-other.ogg", StartedAt = DateTimeOffset.UtcNow, Format = "ogg" }).Id);
        database.SetTranscriptJob("job-7", world.Time.GetUtcNow(), resumed);
        database.SetTranscriptJobPolls(120, resumed);
        database.SetTranscriptStatus(TranscriptStatus.Pending, lost);
        ai.AutoSummarize = false;
        world.Network.Route(request => request.Url.AbsolutePath switch
        {
            "/v1/audio/transcriptions/jobs/job-7" => new Answer(200, """{"dialogue":[{"speaker":"customer","start":0,"end":2,"text":"Labas"}]}"""),
            "/v1/account" => new Answer(200, """{"tier":"free"}"""),
            "/v1/models" => new Answer(200, """{"data":[]}"""),
            _ => null,
        });
        using var library = Library(signedIn: true);
        await library.ResumeTranscriptions();

        Assert.Equal(TranscriptStatus.Done, library.Recording(resumed)?.TranscriptStatus);
        Assert.Equal([30], world.Time.Waits.Select(wait => wait.TotalSeconds));
        Assert.Equal(TranscriptStatus.Failed, library.Recording(lost)?.TranscriptStatus);
        Assert.Equal(LibraryStore.Interrupted, library.TranscriptionErrors[lost]);
        Assert.Null(library.Recording(resumed)?.SummaryShort);
        Assert.DoesNotContain(world.Network.Requests, request => request.Url.AbsolutePath == "/v1/chat/completions");
    }

    [Fact]
    public async Task TheFolderIsIndexedAndMissingFilesAreHidden()
    {
        using var library = Library();
        var named = RecordingFile("rec-2026-10-25_09-21-41-Meet.ogg");
        var manual = RecordingFile("rec-2026-10-26_18-00-00.OGG");
        var other = RecordingFile("voice memo.ogg");
        File.WriteAllText(Path.Combine(folder, "rec-2026-10-25_09-21-41-Meet.notes.txt"), "Ask about price");
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "not a recording");
        var gone = Assert.NotNull(database.SaveRecording(new Recording { FileName = "rec-gone.ogg", StartedAt = DateTimeOffset.UtcNow, Format = "ogg" }).Id);

        await library.StartAsync();

        Assert.Equal(3, library.Recordings.Count);
        Assert.True(database.Recording(gone)?.FileMissing);
        var meet = Assert.IsType<Recording>(library.Recording(Path.GetFileName(named)));
        Assert.True(meet is { SourceLabel: "Meet", AutoStarted: true, Notes: "Ask about price", Duration: 42, SizeBytes: 4, Format: "ogg" });
        Assert.Equal(new DateTime(2026, 10, 25, 9, 21, 41), LocalCalendar.Current.WallClock(meet.StartedAt));
        Assert.False(File.Exists(Path.Combine(folder, "rec-2026-10-25_09-21-41-Meet.notes.txt")));
        Assert.True(library.Recording(Path.GetFileName(manual)) is { SourceLabel: null, AutoStarted: false, Format: "ogg" });
        Assert.NotNull(library.Recording(Path.GetFileName(other)));
        Assert.Equal(["Google Meet call", "Recording", "Recording"], library.Recordings.Select(recording => recording.ChannelName).Order());

        File.Delete(other);
        File.WriteAllText(Path.Combine(folder, "rec-gone.ogg"), "OggS back");
        await library.SyncFolderAsync();
        Assert.Equal(3, library.Recordings.Count);
        Assert.True(database.Recording(Path.GetFileName(other))?.FileMissing);
        Assert.False(database.Recording(gone)?.FileMissing);
        await library.ReindexAsync([Path.Combine(folder, "rec-gone.ogg")]);
        Assert.Equal(9, database.Recording(gone)?.SizeBytes);

        var abandoned = Assert.NotNull(library.RegisterProcessing(Path.Combine(folder, "rec-2026-10-27_10-00-00.ogg"), DateTimeOffset.UtcNow, 3, null));
        library.AbandonProcessing(abandoned);
        Assert.True(library.Recording(abandoned) is null && library.Processing.Count == 0);
    }

    [Fact]
    public async Task ConnectionChecksReportTheServerInUse()
    {
        UseOwnServer();
        using var library = Library();
        world.Network.Route(request => request.Url.AbsolutePath == "/v1/models"
            ? new Answer(200, """{"data":[{"id":"whisper-1"},{"id":"qwen3"}]}""")
            : null);
        await library.CheckConnectionAsync();
        Assert.Equal("Connected; model “whisper-1” is available.", library.ConnectionStatus);
        await library.CheckSummaryConnectionAsync();
        Assert.Equal("Connected; model “qwen3” is available.", library.SummaryConnectionStatus);
        Assert.Equal("qwen3", ai.Summary.Model);

        library.Choose(Assert.IsType<AIPreset>(AIPreset.Named("ollama")), AIPurpose.Summary);
        Assert.Null(library.SummaryConnectionStatus);
        Assert.NotNull(library.ConnectionStatus);
        world.Network.Route(_ => new Answer(404, "{}"));
        await library.CheckSummaryConnectionAsync();
        Assert.Equal("http://localhost:11434/v1 answered 404. Check the server address.", library.SummaryConnectionStatus);
    }
}
