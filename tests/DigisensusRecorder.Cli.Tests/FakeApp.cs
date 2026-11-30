using System.Text;
using System.Text.Json;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.Cli.Tests;

internal sealed class FakeApp : IDisposable
{
    private readonly Lock gate = new();
    private readonly List<JsonElement> requests = [];
    private readonly AgentSocketServer server;
    private string reply = """{"ok":true,"result":{}}""";

    public FakeApp()
    {
        Name = "dsrec-cli-" + Guid.NewGuid().ToString("N")[..12];
        server = new AgentSocketServer(Name, Respond);
    }

    public string Name { get; }

    public AgentSocketClient Client => new(Name) { RetryInterval = TimeSpan.FromMilliseconds(50), Retries = 2 };

    public IReadOnlyList<JsonElement> Requests
    {
        get
        {
            lock (gate) return [.. requests];
        }
    }

    public FakeApp Listening()
    {
        server.Start();
        return this;
    }

    public void Answer(object? result) =>
        reply = AgentJson.Compact(new Dictionary<string, object?> { ["ok"] = true, ["result"] = result });

    public void Fail(string message) =>
        reply = AgentJson.Compact(new Dictionary<string, object?> { ["ok"] = false, ["error"] = message });

    public void Dispose() => server.Stop();

    private Task<byte[]> Respond(byte[] request)
    {
        var parsed = AgentJson.Object(Encoding.UTF8.GetString(request)) ?? default;
        lock (gate) requests.Add(parsed);
        return Task.FromResult(Encoding.UTF8.GetBytes(reply));
    }
}
