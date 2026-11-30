using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace DigisensusRecorder.Core;

public sealed class AgentSocketClient(string name, Action? launch = null)
{
    public const string NotAccepting =
        "Digisensus Recorder isn't accepting agent commands. Open the app, go to Settings › Advanced › AI agents, "
        + "and turn on “Allow AI agents to control this app”.";

    public TimeSpan RetryInterval { get; init; } = TimeSpan.FromMilliseconds(200);

    public int Retries { get; init; } = 40;

    public Stream? Connect()
    {
        var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
        try
        {
            pipe.Connect(RetryInterval);
            return pipe;
        }
        catch (Exception error) when (error is TimeoutException or IOException or UnauthorizedAccessException)
        {
            pipe.Dispose();
            return null;
        }
    }

    public Stream ConnectLaunchingIfNeeded()
    {
        if (Connect() is { } connected) return connected;

        launch?.Invoke();

        for (var attempt = 0; attempt < Retries; attempt++)
        {
            var started = Stopwatch.GetTimestamp();
            if (Connect() is { } pipe) return pipe;
            var rest = RetryInterval - Stopwatch.GetElapsedTime(started);
            if (rest > TimeSpan.Zero) Thread.Sleep(rest);
        }
        throw new AppError(NotAccepting);
    }

    public JsonElement Send(string command, IReadOnlyDictionary<string, object?> arguments, string client)
    {
        using var pipe = ConnectLaunchingIfNeeded();

        var request = new Dictionary<string, object?> { ["command"] = command, ["args"] = arguments, ["client"] = client };
        try
        {
            pipe.Write(Encoding.UTF8.GetBytes(JsonText.Compact(request) + "\n"));
            pipe.Flush();
        }
        catch (IOException)
        {
            throw new AppError("Lost the connection to the app.");
        }

        using var reply = new MemoryStream();
        try
        {
            pipe.CopyTo(reply);
        }
        catch (IOException)
        {
        }
        if (JsonRead.Object(reply.ToArray()) is not { } json) throw new AppError("The app sent an unreadable reply.");
        if (json.Flag("ok") != true) throw new AppError(json.Str("error") ?? "The command failed.");
        return json.Member("result") ?? JsonRead.EmptyObject;
    }
}
