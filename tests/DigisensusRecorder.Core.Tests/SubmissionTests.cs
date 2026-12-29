using System.Text;

namespace DigisensusRecorder.Core.Tests;

public sealed class SubmissionTests : IDisposable
{
    private readonly World world = new();
    private readonly string folder = Path.Combine(Path.GetTempPath(), $"dsrec-submission-{Guid.NewGuid()}");
    private readonly AppDatabase database = AppDatabase.InMemory();
    private readonly AISettings ai;

    public SubmissionTests()
    {
        Directory.CreateDirectory(folder);
        ai = new AISettings(world.Settings, world.Secrets) { Service = AIService.Off };
    }

    public void Dispose()
    {
        database.Dispose();
        world.Dispose();
        Directory.Delete(folder, recursive: true);
    }

    private static Recording Call(string? app = "Zoom") => new()
    {
        FileName = "rec-2026-01-01_10-00-00-Zoom.ogg",
        StartedAt = new DateTimeOffset(2026, 1, 1, 9, 0, 0, TimeSpan.Zero),
        SourceLabel = app,
        Format = "ogg",
    };

    private static IReadOnlyDictionary<string, string> Values(string? app = "Zoom") =>
        SubmissionPayload.Values(Call(app), TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(2), "test", "test"));

    private static string[] Fields(string payload, string? app = "Zoom") =>
        [.. SubmissionPayload.Fields(Assert.NotNull(SubmissionPayload.Object(payload)), Values(app)).Select(field => $"{field.Key}={field.Value}")];

    private LibraryStore Library() => new(folder, database, ai, world.Account(), world.Language, world.Settings, world.Http, world.AppVersion,
        world.Audio, new RememberingTrash(), new RememberingOpener(), world.Log, world.Time);

    private void SetUp(bool automatic) => ai.Submission = ai.Submission with
    {
        Endpoint = "https://scoring.example/api/v1/conversations", Token = "secret", IsEnabled = true, SubmitsNewCalls = automatic,
    };

    private (long Id, string File) Processed(LibraryStore library)
    {
        var file = Path.Combine(folder, Call().FileName);
        File.WriteAllText(file, "OggS audio");
        return (Assert.NotNull(library.RegisterProcessing(file, Call().StartedAt, 12, new CallSource("Zoom", "zoom"))), file);
    }

    [Fact]
    public void PlaceholdersGetTheCallTimeAndTheApp()
    {
        Assert.Equal(
            ["company_id=", "account_id=", "channel=call", "conversation_timestamp=2026-01-01T11:00:00+02:00", "metadata[app]=Zoom"],
            Fields(SubmissionSettings.Example));
        Assert.Equal(["note=Zoom at 2026-01-01T11:00:00+02:00"], Fields("""{"note":"{{app_name}} at {{call_timestamp}}"}"""));
    }

    [Fact]
    public void APlaceholderWithoutAValueLeavesItsKeyOut()
    {
        const string payload = """{"a":1,"metadata":{"app":"{{app_name}}"},"list":["{{app_name}}","x"]}""";
        Assert.Equal(["a=1", "list[0]=x"], Fields(payload, app: null));
        Assert.Equal("""{"a":1,"metadata":{},"list":["x"]}""", SubmissionPayload.Json(Assert.NotNull(SubmissionPayload.Object(payload)), Values(null)));
    }

    [Fact]
    public void EveryKindOfValueBecomesAField() => Assert.Equal(
        ["n=12345678901234567", "d=1.5", "yes=true", "no=false", "o[p][0][q]=r", "o[p][1]=2"],
        Fields("""{"n":12345678901234567,"d":1.5,"yes":true,"no":false,"nothing":null,"o":{"p":[{"q":"r"},2]}}"""));

    [Fact]
    public void AnAppNameCannotBreakTheJSON()
    {
        const string name = "Ačiū \"quoted\" \\ name";
        var json = SubmissionPayload.Json(Assert.NotNull(SubmissionPayload.Object("""{"app":"{{app_name}}"}""")), Values(name));
        Assert.Equal(name, SubmissionPayload.Object(json)?.Str("app"));
        Assert.Contains("Ačiū", json);
    }

    [Theory]
    [InlineData("https://example.com/ingest", "{}", true)]
    [InlineData(" http://localhost:8080/ingest ", "{}", true)]
    [InlineData("", "{}", false)]
    [InlineData("example.com", "{}", false)]
    [InlineData("ftp://example.com", "{}", false)]
    [InlineData("https://example.com", "[]", false)]
    [InlineData("https://example.com", "{“a”: 1}", false)]
    public void ReadyNeedsAnAddressAndAJSONObject(string endpoint, string payload, bool ready) =>
        Assert.Equal(ready, new SubmissionSettings { Endpoint = endpoint, Payload = payload }.IsReady);

    [Fact]
    public void NothingIsSubmittedUntilItIsSetUpAndTheTokenIsASecret()
    {
        Assert.False(ai.Submission.SubmitsNewCalls || ai.Submission.IsReady);
        SetUp(automatic: true);
        Assert.Equal("secret", world.Secrets.Get(SubmissionSettings.TokenSecret));
        Assert.Equal(ai.Submission, new AISettings(world.Settings, world.Secrets).Submission);
    }

    [Fact]
    public async Task ANewCallIsSubmittedByItselfWithItsAudio()
    {
        SetUp(automatic: true);
        world.Network.AlwaysAnswer(202, "{}");
        using var library = Library();
        var (id, file) = Processed(library);
        await library.FinishProcessing(id, file, 12);

        var request = Assert.Single(world.Network.Requests);
        Assert.Equal("https://scoring.example/api/v1/conversations", request.Url.AbsoluteUri);
        Assert.True(request.Header("Authorization") == "Bearer secret" && request.Header("Accept") == "application/json");
        var body = Encoding.UTF8.GetString(request.Body);
        Assert.Contains("name=\"metadata[app]\"\r\n\r\nZoom\r\n", body);
        Assert.Contains("name=\"audio_file\"; filename=\"rec-2026-01-01_10-00-00-Zoom.ogg\"\r\nContent-Type: audio/ogg\r\n\r\nOggS audio\r\n", body);
        var saved = Assert.IsType<Recording>(library.Recording(id));
        Assert.True(saved is { SubmissionStatus: SubmissionStatus.Done, SubmissionError: null, SubmittedAt: not null });
        Assert.Equal(saved.SubmissionKey, request.Header("Idempotency-Key"));
    }

    [Fact]
    public async Task NothingIsSubmittedWhileItIsSwitchedOff()
    {
        SetUp(automatic: true);
        ai.Submission = ai.Submission with { IsEnabled = false };
        using var library = Library();
        var (id, file) = Processed(library);
        await library.FinishProcessing(id, file, 12);
        var recording = Assert.IsType<Recording>(library.Recording(id));
        Assert.False(library.CanSubmit(recording));
        await library.SubmitAsync(recording);
        Assert.Empty(world.Network.Requests);
        Assert.Equal(SubmissionStatus.None, library.Recording(id)?.SubmissionStatus);
    }

    [Fact]
    public async Task ACallWaitsForAClickUnlessAutomaticIsOn()
    {
        SetUp(automatic: false);
        world.Network.AlwaysAnswer(422, """{"error":"Validation failed","messages":{"account_id":["The account id field is required."]}}""");
        using var library = Library();
        var (id, file) = Processed(library);
        await library.FinishProcessing(id, file, 12);
        Assert.Empty(world.Network.Requests);

        await library.SubmitAsync(Assert.IsType<Recording>(library.Recording(id)));
        var refused = Assert.IsType<Recording>(library.Recording(id));
        Assert.Equal(SubmissionStatus.Failed, refused.SubmissionStatus);
        Assert.Equal("The endpoint answered 422: Validation failed · The account id field is required.", refused.SubmissionError);

        world.Network.AlwaysAnswer(200, "{}");
        await library.SubmitAsync(refused);
        var done = Assert.IsType<Recording>(library.Recording(id));
        Assert.True(done.SubmissionStatus == SubmissionStatus.Done && done.SubmissionKey == refused.SubmissionKey);
        await library.SubmitAsync(done);
        Assert.NotEqual(done.SubmissionKey, library.Recording(id)?.SubmissionKey);
        Assert.Equal(3, world.Network.Requests.Count);
    }

    [Fact]
    public async Task ABusyEndpointIsTriedAgainOnlyForAutomaticSubmissions()
    {
        SetUp(automatic: true);
        world.Network.Enqueue(503, "");
        world.Network.Enqueue(429, "");
        world.Network.Enqueue(202, "{}");
        using var library = Library();
        var (id, file) = Processed(library);
        await library.FinishProcessing(id, file, 12);
        Assert.Equal(SubmissionStatus.Done, library.Recording(id)?.SubmissionStatus);
        Assert.Equal([30, 120], world.Time.Waits.Select(wait => wait.TotalSeconds));
        Assert.Single(world.Network.Requests.Select(request => request.Header("Idempotency-Key")).Distinct());

        world.Network.Forget();
        world.Network.AlwaysAnswer(503, "");
        await library.SubmitAsync(Assert.IsType<Recording>(library.Recording(id)));
        Assert.Single(world.Network.Requests);
        Assert.Equal("The endpoint answered 503.", library.Recording(id)?.SubmissionError);
    }

    public static TheoryData<string> Withdrawals => ["off", "manual", "moved"];

    [Theory]
    [MemberData(nameof(Withdrawals))]
    public async Task RetriesStopWhenSubmittingIsWithdrawn(string withdrawal)
    {
        SetUp(automatic: true);
        world.Network.Route(_ =>
        {
            ai.Submission = withdrawal switch
            {
                "off" => ai.Submission with { IsEnabled = false },
                "manual" => ai.Submission with { SubmitsNewCalls = false },
                _ => ai.Submission.MovedTo("https://other.example/ingest"),
            };
            return new Answer(503, "");
        });
        using var library = Library();
        var (id, file) = Processed(library);
        await library.FinishProcessing(id, file, 12);
        Assert.Equal("scoring.example", Assert.Single(world.Network.Requests).Url.Host);
        Assert.True(library.Recording(id) is { SubmissionStatus: SubmissionStatus.Failed, SubmissionError: "Submitting was interrupted. Try again." });
    }

    [Theory]
    [InlineData("https://scoring.example/other", true)]
    [InlineData("https://SCORING.example:443/x", true)]
    [InlineData("http://scoring.example/api/v1/conversations", false)]
    [InlineData("https://scoring.example:8443/", false)]
    [InlineData("https://scoring.example.evil.test/", false)]
    [InlineData("", false)]
    public void AnotherServerGetsNeitherTheTokenNorNewCalls(string endpoint, bool sameServer)
    {
        SetUp(automatic: true);
        var moved = ai.Submission.MovedTo(endpoint);
        Assert.Equal(endpoint, moved.Endpoint);
        Assert.Equal((sameServer ? "secret" : "", sameServer), (moved.Token, moved.SubmitsNewCalls));
        Assert.Equal("typed first", new SubmissionSettings { Token = "typed first" }.MovedTo(endpoint).Token);
    }

    [Fact]
    public async Task ASubmissionCutOffByQuittingCanBeSentAgain()
    {
        SetUp(automatic: false);
        using var library = Library();
        var (id, file) = Processed(library);
        await library.FinishProcessing(id, file, 12);
        var key = database.StartSubmission(id);
        await library.StartAsync();
        Assert.True(library.Recording(id) is { SubmissionStatus: SubmissionStatus.Failed, SubmissionError: "Submitting was interrupted. Try again." });
        Assert.Equal(key, database.StartSubmission(id));
    }

    [Theory]
    [InlineData("""{"error":{"message":"No."}}""", "No.")]
    [InlineData("""{"message":"Unauthenticated."}""", "Unauthenticated.")]
    [InlineData("plain words", "plain words")]
    [InlineData("<html><body>502</body></html>", "")]
    public void RefusalsAreExplainedInTheServersWords(string body, string explanation) =>
        Assert.Equal(explanation, SubmissionClient.Explanation(Encoding.UTF8.GetBytes(body)));
}
