using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DigisensusRecorder.Audio;

public delegate int StereoFrames(Span<float> interleaved);

public sealed class AudioOutput : IDisposable
{
    public const int SampleRate = OggOpusStream.SampleRate;
    public const int Channels = 2;
    public const int MostQueuedFrames = SampleRate / 5;
    private static readonly TimeSpan RefillInterval = TimeSpan.FromMilliseconds(10);
    private static readonly TimeSpan LongestWaitForThread = TimeSpan.FromSeconds(2);

    private readonly StereoFrames source;
    private readonly IAudioDevice device;
    private readonly object gate = new();
    private readonly AutoResetEvent wake = new(false);
    private Thread? thread;
    private bool wantPlaying;
    private bool flushRequested;
    private volatile bool closing;
    private volatile Queue queue = new(0, 0, false);

    private bool isOpen;
    private bool started;
    private bool sourceEnded;
    private long lastDeviceCheck;
    private long? failingSince;
    private float[] block = [];

    public AudioOutput(StereoFrames source, IAudioDevice device)
    {
        this.source = source;
        this.device = device;
    }

    public Action? OnEnded { get; set; }

    public Action<Exception>? OnFailure { get; set; }

    public TimeSpan RetryInterval { get; init; } = TimeSpan.FromMilliseconds(200);

    public TimeSpan GiveUpAfter { get; init; } = TimeSpan.FromSeconds(3);

    public TimeSpan DeviceCheckInterval { get; init; } = TimeSpan.FromSeconds(1);

    public bool IsPlaying
    {
        get
        {
            lock (gate) return wantPlaying;
        }
    }

    public double QueuedFrames
    {
        get
        {
            var latest = queue;
            if (!latest.IsDraining) return latest.Frames;
            return Math.Max(0, latest.Frames - Stopwatch.GetElapsedTime(latest.At).TotalSeconds * SampleRate);
        }
    }

    public void Play()
    {
        lock (gate)
        {
            if (closing) return;
            wantPlaying = true;
            if (thread is null)
            {
                thread = new Thread(Run) { IsBackground = true, Name = "audio output" };
                thread.Start();
            }
            wake.Set();
        }
    }

    public void Pause()
    {
        lock (gate)
        {
            if (closing) return;
            wantPlaying = false;
            queue = new Queue(QueuedFrames, Stopwatch.GetTimestamp(), false);
            wake.Set();
        }
    }

    public void Flush(Action? reposition = null)
    {
        lock (gate)
        {
            if (closing) return;
            reposition?.Invoke();
            flushRequested = true;
            queue = new Queue(0, Stopwatch.GetTimestamp(), false);
            wake.Set();
        }
    }

    public void Dispose()
    {
        Thread? running;
        lock (gate)
        {
            if (closing) return;
            closing = true;
            wantPlaying = false;
            running = thread;
            wake.Set();
        }
        if (running is null || (running != Thread.CurrentThread && running.Join(LongestWaitForThread))) wake.Dispose();
    }

    private void Run()
    {
        device.ThreadStarted();
        var wait = Timeout.InfiniteTimeSpan;
        while (true)
        {
            wake.WaitOne(wait);
            if (closing) break;
            wait = Step();
        }
        Close();
        device.ThreadEnding();
    }

    private TimeSpan Step()
    {
        try
        {
            return Advance();
        }
        catch (Exception error) when (IsDeviceTrouble(error))
        {
            Close();
            failingSince ??= Stopwatch.GetTimestamp();
            return Stopwatch.GetElapsedTime(failingSince.Value) < GiveUpAfter ? RetryInterval : GiveUp(error);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or OggOpusException)
        {
            Close();
            return GiveUp(error);
        }
    }

    private static bool IsDeviceTrouble(Exception error) => error is COMException or InvalidCastException;

    private TimeSpan GiveUp(Exception error)
    {
        failingSince = null;
        lock (gate) wantPlaying = false;
        if (!closing) OnFailure?.Invoke(error);
        return Timeout.InfiniteTimeSpan;
    }

    private TimeSpan Advance()
    {
        bool playing;
        lock (gate) playing = wantPlaying;
        if (playing && isOpen && DefaultDeviceChanged()) Close();
        if (playing && !isOpen) Open();

        var ended = false;
        lock (gate)
        {
            if (flushRequested)
            {
                flushRequested = false;
                sourceEnded = false;
                Discard();
            }
            if (!isOpen)
            {
                failingSince = null;
                queue = new Queue(0, Stopwatch.GetTimestamp(), false);
                return Timeout.InfiniteTimeSpan;
            }
            if (!wantPlaying)
            {
                Halt();
                queue = new Queue(device.QueuedFrames(), Stopwatch.GetTimestamp(), false);
                return Timeout.InfiniteTimeSpan;
            }

            var queued = Refill();
            if (!started)
            {
                device.Start();
                started = true;
            }
            queue = new Queue(queued, Stopwatch.GetTimestamp(), true);
            failingSince = null;
            if (sourceEnded && queued == 0)
            {
                wantPlaying = false;
                ended = true;
                Halt();
                queue = new Queue(0, Stopwatch.GetTimestamp(), false);
            }
        }
        if (!ended) return RefillInterval;
        if (!closing) OnEnded?.Invoke();
        return Timeout.InfiniteTimeSpan;
    }

    private int Refill()
    {
        var queued = device.QueuedFrames();
        var room = Math.Min(device.Capacity, MostQueuedFrames) - queued;
        if (room <= 0 || sourceEnded) return queued;

        if (block.Length < room * Channels) block = new float[room * Channels];
        var frames = source(block.AsSpan(0, room * Channels));
        if (frames < room) sourceEnded = true;
        if (frames <= 0) return queued;

        device.Write(block.AsSpan(0, frames * Channels));
        return queued + frames;
    }

    private void Discard()
    {
        if (!isOpen) return;
        Halt();
        device.Reset();
    }

    private void Halt()
    {
        if (!started) return;
        started = false;
        device.Stop();
    }

    private bool DefaultDeviceChanged()
    {
        if (started && Stopwatch.GetElapsedTime(lastDeviceCheck) < DeviceCheckInterval) return false;
        lastDeviceCheck = Stopwatch.GetTimestamp();
        return device.DefaultHasChanged();
    }

    private void Open()
    {
        device.Open();
        isOpen = true;
        started = false;
        lastDeviceCheck = Stopwatch.GetTimestamp();
    }

    private void Close()
    {
        device.Close();
        isOpen = false;
        started = false;
        queue = new Queue(0, Stopwatch.GetTimestamp(), false);
    }

    private sealed record Queue(double Frames, long At, bool IsDraining);
}
