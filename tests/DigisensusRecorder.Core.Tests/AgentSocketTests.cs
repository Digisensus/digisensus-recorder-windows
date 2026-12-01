using System.IO.Pipes;
using System.Text;

namespace DigisensusRecorder.Core.Tests;

public sealed class AgentSocketTests : IDisposable
{
    private readonly string name = "dsrec-test-" + Guid.NewGuid().ToString("N")[..12];
    private readonly List<AgentSocketServer> servers = [];
    private readonly Lock gate = new();
    private readonly List<string> requests = [];

    public void Dispose()
    {
        foreach (var server in servers) server.Stop();
    }

    private AgentSocketServer Server(Func<byte[], Task<byte[]>> handler, TimeSpan? ioTimeout = null)
    {
        var server = new AgentSocketServer(name, handler) { IoTimeout = ioTimeout ?? AgentSocket.IoTimeout };
        servers.Add(server);
        return server;
    }

    private AgentSocketServer Answering(string reply)
    {
        var server = Server(request =>
        {
            lock (gate) requests.Add(Encoding.UTF8.GetString(request));
            return Task.FromResult(Encoding.UTF8.GetBytes(reply));
        });
        server.Start();
        return server;
    }

    private AgentSocketClient Client(Action? launch = null) =>
        new(name, launch) { RetryInterval = TimeSpan.FromMilliseconds(100), Retries = 3 };

    private NamedPipeClientStream Connected()
    {
        var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
        pipe.Connect(2000);
        return pipe;
    }

    private static string ReadToEnd(Stream pipe)
    {
        using var reply = new MemoryStream();
        pipe.CopyTo(reply);
        return Encoding.UTF8.GetString(reply.ToArray());
    }

    [Fact]
    public void ARequestIsOneLineOfJsonAndTheReplyComesBackAsItsResult()
    {
        Answering("""{"ok":true,"result":{"recording":false,"note":"ačiū"}}""");

        var result = Client().Send("get_status", new Dictionary<string, object?> { ["limit"] = 5L, ["query"] = "kaina/“x”" }, "tests");

        Assert.Equal("ačiū", result.Str("note"));
        Assert.False(result.Flag("recording"));
        var request = Assert.Single(requests);
        Assert.EndsWith("\n", request);
        var sent = Assert.NotNull(JsonRead.Object(request));
        Assert.Equal("get_status", sent.Str("command"));
        Assert.Equal("tests", sent.Str("client"));
        Assert.Equal(5, sent.Obj("args")?.Int("limit"));
        Assert.Equal("kaina/“x”", sent.Obj("args")?.Str("query"));
    }

    [Fact]
    public void AReplyWithoutAResultIsAnEmptyObject()
    {
        Answering("""{"ok":true}""");

        Assert.Equal("{}", Client().Send("stop_recording", new Dictionary<string, object?>(), "tests").GetRawText());
    }

    [Fact]
    public void AFailedCommandCarriesTheAppsMessage()
    {
        Answering("""{"ok":false,"error":"Not recording."}""");

        var failure = Assert.Throws<AppError>(() => Client().Send("stop_recording", new Dictionary<string, object?>(), "tests"));

        Assert.Equal("Not recording.", failure.Message);
    }

    [Fact]
    public void AFailureWithoutAMessageStillFails()
    {
        Answering("""{"ok":false}""");

        var failure = Assert.Throws<AppError>(() => Client().Send("stop_recording", new Dictionary<string, object?>(), "tests"));

        Assert.Equal("The command failed.", failure.Message);
    }

    [Fact]
    public void AnUnreadableReplyIsReported()
    {
        Answering("not json");

        var failure = Assert.Throws<AppError>(() => Client().Send("get_status", new Dictionary<string, object?>(), "tests"));

        Assert.Equal("The app sent an unreadable reply.", failure.Message);
    }

    [Fact]
    public void WithNothingListeningTheClientTriesToOpenTheAppAndThenSaysWhatToDo()
    {
        var launches = 0;

        var failure = Assert.Throws<AppError>(() => Client(() => launches++).Send("get_status", new Dictionary<string, object?>(), "tests"));

        Assert.Equal(1, launches);
        Assert.Equal(AgentSocketClient.NotAccepting, failure.Message);
        Assert.StartsWith("Digisensus Recorder isn't accepting agent commands. Open the app, go to Settings › Advanced › AI agents", failure.Message);
    }

    [Fact]
    public void TheClientWaitsForTheAppItOpened()
    {
        var server = Server(_ => Task.FromResult("""{"ok":true,"result":{"recording":true}}"""u8.ToArray()));

        var result = Client(server.Start).Send("get_status", new Dictionary<string, object?>(), "tests");

        Assert.True(result.Flag("recording"));
    }

    [Fact]
    public void ARunningAppIsNotOpenedAgain()
    {
        Answering("""{"ok":true,"result":{}}""");
        var launches = 0;

        Client(() => launches++).Send("get_status", new Dictionary<string, object?>(), "tests");

        Assert.Equal(0, launches);
    }

    [Fact]
    public void StoppingClosesThePipeAndStartingOpensItAgain()
    {
        var server = Answering("""{"ok":true,"result":{}}""");
        Assert.True(server.IsListening);
        Client().Send("get_status", new Dictionary<string, object?>(), "tests");

        server.Stop();
        Assert.False(server.IsListening);
        Assert.Throws<AppError>(() => Client().Send("get_status", new Dictionary<string, object?>(), "tests"));

        server.Start();
        Assert.True(server.IsListening);
        Client().Send("get_status", new Dictionary<string, object?>(), "tests");
        Assert.Equal(2, requests.Count);
    }

    [Fact]
    public void StartingTwiceKeepsOnePipe()
    {
        var server = Answering("""{"ok":true,"result":{}}""");

        server.Start();

        Client().Send("get_status", new Dictionary<string, object?>(), "tests");
        Assert.Single(requests);
    }

    [Fact]
    public void ASecondServerCannotTakeTheSamePipe()
    {
        Answering("""{"ok":true,"result":{"owner":"first"}}""");
        var second = Server(_ => Task.FromResult("""{"ok":true,"result":{"owner":"second"}}"""u8.ToArray()));

        var failure = Assert.ThrowsAny<Exception>(second.Start);

        Assert.True(failure is IOException or UnauthorizedAccessException, failure.GetType().Name);
        Assert.False(second.IsListening);
        Assert.Equal("first", Client().Send("get_status", new Dictionary<string, object?>(), "tests").Str("owner"));
    }

    [Fact]
    public async Task ManyClientsAtOnceAreAllAnsweredFourAtATime()
    {
        var working = 0;
        var most = 0;
        var server = Server(async _ =>
        {
            lock (gate) most = Math.Max(most, ++working);
            await Task.Delay(60);
            lock (gate) working--;
            return """{"ok":true,"result":{"done":true}}"""u8.ToArray();
        });
        server.Start();
        var patient = new AgentSocketClient(name) { RetryInterval = TimeSpan.FromMilliseconds(100), Retries = 100 };

        var answers = await Task.WhenAll(Enumerable.Range(0, 14).Select(_ =>
            Task.Run(() => patient.Send("get_status", new Dictionary<string, object?>(), "tests").Flag("done"))));

        Assert.All(answers, done => Assert.True(done));
        Assert.InRange(most, 1, AgentSocket.OpenSlots);
    }

    [Fact]
    public void ALongReplyArrivesWhole()
    {
        var transcript = string.Concat(Enumerable.Repeat("Labas, čia ilgas pokalbis. ", 120_000));
        Answering(JsonText.Compact(new Dictionary<string, object?>
        {
            ["ok"] = true,
            ["result"] = new Dictionary<string, object?> { ["text"] = transcript },
        }));

        Assert.Equal(transcript, Client().Send("export_transcript", new Dictionary<string, object?>(), "tests").Str("text"));
    }

    [Fact]
    public void AClientThatSaysNothingIsLetGoAfterTheTimeout()
    {
        Server(_ => Task.FromResult("{}"u8.ToArray()), ioTimeout: TimeSpan.FromMilliseconds(150)).Start();
        using var silent = Connected();

        Assert.Equal("", ReadToEnd(silent));
        Assert.Empty(requests);
    }

    [Fact]
    public void ARequestWithoutItsNewlineIsAnsweredOnceTheClientGoesQuiet()
    {
        var server = Server(request =>
        {
            lock (gate) requests.Add(Encoding.UTF8.GetString(request));
            return Task.FromResult("""{"ok":true}"""u8.ToArray());
        }, ioTimeout: TimeSpan.FromMilliseconds(150));
        server.Start();
        using var slow = Connected();

        slow.Write("""{"command":"get_status"}"""u8);
        slow.Flush();

        Assert.Equal("{\"ok\":true}\n", ReadToEnd(slow));
        Assert.Equal("""{"command":"get_status"}""", Assert.Single(requests));
    }

    [Fact]
    public void OnlyTheFirstLineOfARequestIsWaitedFor()
    {
        Answering("""{"ok":true}""");
        using var pipe = Connected();

        pipe.Write("{\"command\":\"get_status\"}\n"u8);
        pipe.Flush();

        Assert.Equal("{\"ok\":true}\n", ReadToEnd(pipe));
    }

    [Fact]
    public void ThePipeIsNamedAfterTheSignedInAccount()
    {
        var mine = AgentSocket.NameFor("OFFICE", "Ona");

        Assert.StartsWith("DigisensusRecorder.agent.", mine);
        Assert.Equal(mine, AgentSocket.NameFor("office", "ona"));
        Assert.NotEqual(mine, AgentSocket.NameFor("OFFICE", "Jonas"));
        Assert.NotEqual(mine, AgentSocket.NameFor("HOME", "Ona"));
        Assert.Equal(41, mine.Length);
        Assert.Equal(
            AgentSocket.UnixPath(Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"))
                ?? AgentSocket.NameFor(Environment.UserDomainName, Environment.UserName),
            AgentSocket.Name);
    }

    [Fact]
    public void OutsideWindowsThePipeIsASocketInTheRuntimeFolder()
    {
        Assert.Null(AgentSocket.UnixPath(null));
        Assert.Null(AgentSocket.UnixPath(""));
        Assert.Null(AgentSocket.UnixPath("run"));
        Assert.Equal(
            OperatingSystem.IsWindows() ? null : "/run/user/1000/digisensus-recorder/agent.sock",
            AgentSocket.UnixPath("/run/user/1000"));
    }
}
