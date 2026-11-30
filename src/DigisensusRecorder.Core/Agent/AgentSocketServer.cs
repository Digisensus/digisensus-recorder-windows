using System.IO.Pipes;

namespace DigisensusRecorder.Core;

public sealed class AgentSocketServer(string name, Func<byte[], Task<byte[]>> handler)
{
    private readonly Lock gate = new();
    private readonly SemaphoreSlim openSlots = new(AgentSocket.OpenSlots);
    private CancellationTokenSource? listening;
    private int openPipes;

    public TimeSpan IoTimeout { get; init; } = AgentSocket.IoTimeout;

    public bool IsListening
    {
        get
        {
            lock (gate) return listening is not null;
        }
    }

    public void Start()
    {
        lock (gate)
        {
            if (listening is not null) return;
            var first = Open();
            listening = new CancellationTokenSource();
            var stopping = listening.Token;
            _ = Task.Run(() => AcceptLoop(first, stopping));
        }
    }

    public void Stop()
    {
        CancellationTokenSource? stopped;
        lock (gate)
        {
            stopped = listening;
            listening = null;
        }
        stopped?.Cancel();
    }

    private NamedPipeServerStream Open()
    {
        lock (gate)
        {
            var options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;
            if (openPipes == 0) options |= PipeOptions.FirstPipeInstance;
            var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                PipeTransmissionMode.Byte, options);
            openPipes++;
            return pipe;
        }
    }

    private NamedPipeServerStream? OpenNext(CancellationToken stopping)
    {
        try
        {
            return Open();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            lock (gate)
            {
                if (listening is { } current && current.Token == stopping) listening = null;
            }
            return null;
        }
    }

    private void Close(NamedPipeServerStream pipe)
    {
        lock (gate)
        {
            pipe.Dispose();
            openPipes--;
        }
    }

    private async Task AcceptLoop(NamedPipeServerStream first, CancellationToken stopping)
    {
        var pipe = first;
        while (true)
        {
            try
            {
                await pipe.WaitForConnectionAsync(stopping);
            }
            catch (OperationCanceledException)
            {
                Close(pipe);
                return;
            }
            catch (IOException)
            {
                var replacement = OpenNext(stopping);
                Close(pipe);
                if (replacement is null) return;
                pipe = replacement;
                continue;
            }

            var client = pipe;
            var next = OpenNext(stopping);
            try
            {
                await openSlots.WaitAsync(stopping);
            }
            catch (OperationCanceledException)
            {
                Close(client);
                if (next is not null) Close(next);
                return;
            }
            _ = Task.Run(() => ServeAndClose(client));
            if (next is null) return;
            pipe = next;
        }
    }

    private async Task ServeAndClose(NamedPipeServerStream client)
    {
        try
        {
            await Serve(client);
        }
        catch (Exception error) when (error is IOException or OperationCanceledException or ObjectDisposedException)
        {
        }
        finally
        {
            Close(client);
            openSlots.Release();
        }
    }

    private async Task Serve(NamedPipeServerStream client)
    {
        var request = await ReadRequest(client);
        if (request.Length == 0) return;

        var reply = await handler(request);

        using var limit = new CancellationTokenSource(IoTimeout);
        await client.WriteAsync((byte[])[.. reply, (byte)'\n'], limit.Token);
        await client.FlushAsync(limit.Token);
    }

    private async Task<byte[]> ReadRequest(Stream client)
    {
        using var limit = new CancellationTokenSource(IoTimeout);
        using var request = new MemoryStream();
        var buffer = new byte[16_384];
        try
        {
            while (request.Length < AgentSocket.RequestLimit)
            {
                var count = await client.ReadAsync(buffer, limit.Token);
                if (count <= 0) break;
                request.Write(buffer, 0, count);
                if (buffer.AsSpan(0, count).Contains((byte)'\n')) break;
            }
        }
        catch (Exception error) when (error is IOException or OperationCanceledException)
        {
        }
        return request.ToArray();
    }
}
