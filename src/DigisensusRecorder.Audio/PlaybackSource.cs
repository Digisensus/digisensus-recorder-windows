namespace DigisensusRecorder.Audio;

public sealed class PlaybackSource : IDisposable
{
    public const int SampleRate = OggOpusStream.SampleRate;
    public const int Channels = 2;
    private const int FeedFrames = 1920;
    private const float GainStep = 1f / 240;

    private readonly object gate = new();
    private readonly OggOpusStream stream;
    private readonly TimeStretcher stretcher = new(Channels);
    private readonly float[] decoded;
    private readonly float[] feed = new float[FeedFrames * Channels];
    private long startFrame;
    private ChannelMode channelMode;
    private float themGain = 1;
    private float meGain = 1;
    private bool disposed;

    public PlaybackSource(string path)
    {
        stream = new OggOpusStream(path);
        decoded = new float[FeedFrames * stream.Channels];
    }

    public double Duration => stream.Duration;

    public double Rate
    {
        get
        {
            lock (gate) return stretcher.Rate;
        }
        set
        {
            lock (gate) stretcher.Rate = value;
        }
    }

    public ChannelMode ChannelMode
    {
        get
        {
            lock (gate) return channelMode;
        }
        set
        {
            lock (gate) channelMode = value;
        }
    }

    public double Position
    {
        get
        {
            lock (gate) return PositionOfNextFrame();
        }
    }

    public bool HasEnded
    {
        get
        {
            lock (gate) return stretcher.IsFinished;
        }
    }

    public double PositionHeard(double queuedFrames)
    {
        lock (gate) return Math.Max(0, PositionOfNextFrame() - queuedFrames * stretcher.Rate / SampleRate);
    }

    public void Seek(double time)
    {
        lock (gate)
        {
            if (disposed) return;
            var frame = Math.Clamp((long)Math.Round(time * SampleRate), 0, stream.Length);
            stream.Seek(frame);
            stretcher.Reset();
            startFrame = frame;
        }
    }

    public int Read(Span<float> stereo)
    {
        lock (gate)
        {
            if (disposed) return 0;
            var wanted = stereo.Length / Channels;
            var written = 0;
            while (written < wanted)
            {
                var count = stretcher.Read(stereo[(written * Channels)..(wanted * Channels)]);
                written += count;
                if (count > 0) continue;
                if (stretcher.IsFinished) break;
                Feed();
            }
            ApplyChannelMode(stereo[..(written * Channels)]);
            return written;
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            stream.Dispose();
        }
    }

    private double PositionOfNextFrame() =>
        Math.Min(stream.Duration, (startFrame + stretcher.InputPosition) / SampleRate);

    private void Feed()
    {
        var frames = stream.Read(decoded);
        if (frames == 0)
        {
            stretcher.Finish();
            return;
        }
        var channels = stream.Channels;
        var right = Math.Min(1, channels - 1);
        for (var frame = 0; frame < frames; frame++)
        {
            feed[frame * Channels] = decoded[frame * channels];
            feed[frame * Channels + 1] = decoded[frame * channels + right];
        }
        stretcher.Write(feed.AsSpan(0, frames * Channels));
    }

    private void ApplyChannelMode(Span<float> stereo)
    {
        var themTarget = channelMode == ChannelMode.Me ? 0f : 1f;
        var meTarget = channelMode == ChannelMode.Them ? 0f : 1f;
        if (themGain == themTarget && meGain == meTarget && themGain == 1 && meGain == 1) return;
        for (var index = 0; index < stereo.Length; index += Channels)
        {
            themGain = Approach(themGain, themTarget);
            meGain = Approach(meGain, meTarget);
            stereo[index] *= themGain;
            stereo[index + 1] *= meGain;
        }
    }

    private static float Approach(float gain, float target) =>
        gain < target ? Math.Min(target, gain + GainStep) : Math.Max(target, gain - GainStep);
}
