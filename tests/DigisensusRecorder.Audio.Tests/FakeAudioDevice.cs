using System.Runtime.InteropServices;

namespace DigisensusRecorder.Audio.Tests;

internal sealed class FakeAudioDevice : IAudioDevice
{
    private readonly object gate = new();
    private readonly HashSet<int> threads = [];
    private readonly List<float> sinceReset = [];
    private int queued;
    private bool failNextCall;
    private bool defaultChanged;

    public int Capacity => 48_000;

    public bool FailsToOpen { get; set; }

    public int Opens { get; private set; }

    public int OpenAttempts { get; private set; }

    public int Closes { get; private set; }

    public int Resets { get; private set; }

    public int ThreadStarts { get; private set; }

    public int ThreadEnds { get; private set; }

    public bool IsOpen { get; private set; }

    public bool IsStarted { get; private set; }

    public long FramesWritten { get; private set; }

    public int Threads
    {
        get
        {
            lock (gate) return threads.Count;
        }
    }

    public int Queued
    {
        get
        {
            lock (gate) return queued;
        }
    }

    public float[] WrittenSinceReset
    {
        get
        {
            lock (gate) return sinceReset.ToArray();
        }
    }

    public void Hear(int frames)
    {
        lock (gate) queued = Math.Max(0, queued - frames);
    }

    public void BreakOnce()
    {
        lock (gate) failNextCall = true;
    }

    public void ChangeDefault()
    {
        lock (gate) defaultChanged = true;
    }

    public void ThreadStarted()
    {
        lock (gate)
        {
            Called();
            ThreadStarts++;
        }
    }

    public void ThreadEnding()
    {
        lock (gate)
        {
            Called();
            ThreadEnds++;
        }
    }

    public void Open()
    {
        lock (gate)
        {
            Called();
            OpenAttempts++;
            if (FailsToOpen) throw new COMException("no device", unchecked((int)0x80070490));
            Opens++;
            IsOpen = true;
            IsStarted = false;
            queued = 0;
            sinceReset.Clear();
        }
    }

    public void Close()
    {
        lock (gate)
        {
            Called();
            if (IsOpen) Closes++;
            IsOpen = false;
            IsStarted = false;
        }
    }

    public bool DefaultHasChanged()
    {
        lock (gate)
        {
            Called();
            var changed = defaultChanged;
            defaultChanged = false;
            return changed;
        }
    }

    public int QueuedFrames()
    {
        lock (gate)
        {
            Used();
            return queued;
        }
    }

    public void Write(ReadOnlySpan<float> stereo)
    {
        lock (gate)
        {
            Used();
            var frames = stereo.Length / 2;
            if (queued + frames > Capacity) throw new InvalidOperationException("too much was written");
            for (var frame = 0; frame < frames; frame++) sinceReset.Add(stereo[frame * 2]);
            queued += frames;
            FramesWritten += frames;
        }
    }

    public void Start()
    {
        lock (gate)
        {
            Used();
            IsStarted = true;
        }
    }

    public void Stop()
    {
        lock (gate)
        {
            Used();
            IsStarted = false;
        }
    }

    public void Reset()
    {
        lock (gate)
        {
            Used();
            if (IsStarted) throw new InvalidOperationException("reset while running");
            Resets++;
            queued = 0;
            sinceReset.Clear();
        }
    }

    private void Used()
    {
        Called();
        if (!IsOpen) throw new InvalidOperationException("used while closed");
        if (!failNextCall) return;
        failNextCall = false;
        throw new COMException("device invalidated", unchecked((int)0x88890004));
    }

    private void Called() => threads.Add(Environment.CurrentManagedThreadId);
}
