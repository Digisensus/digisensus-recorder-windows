namespace DigisensusRecorder.Audio;

public enum StereoChannel
{
    Left,
    Right,
}

public sealed class StereoWriter : IDisposable
{
    public const int SampleRate = 48_000;
    private const int Tolerance = SampleRate / 10;
    private const int MaxLag = SampleRate * 2;
    private const int FlushChunk = SampleRate / 5;
    private const int LongestStartOffset = SampleRate * 5;

    private sealed class Track
    {
        public readonly SampleBuffer Samples = new();
        public TimeSpan? Origin;
        public bool Started;
    }

    private readonly WavWriter file;
    private readonly StereoProcessor? processor;
    private readonly Track left = new();
    private readonly Track right = new();
    private TimeSpan? origin;
    private long written;
    private short[] interleaved = [];

    public Action<float, float>? OnLevels { get; set; }

    public (double Left, double Right)? SpeechSeconds =>
        processor is null ? null : (processor.LeftSpeechSeconds, processor.RightSpeechSeconds);

    public StereoWriter(string path, StereoProcessor? processor)
    {
        this.processor = processor;
        file = new WavWriter(path, SampleRate, 2);
    }

    public void Append(ReadOnlySpan<float> mono, TimeSpan pts, StereoChannel channel)
    {
        if (mono.IsEmpty) return;
        var start = origin ?? pts;
        origin = start;

        var track = channel == StereoChannel.Left ? left : right;
        var end = written + track.Samples.Count;
        var expected = Index(pts, track.Origin ?? start);

        var tolerance = Tolerance;
        if (!track.Started)
        {
            track.Started = true;
            if (Math.Abs(expected - end) > LongestStartOffset)
            {
                track.Origin = pts - TimeSpan.FromSeconds(end / (double)SampleRate);
                expected = end;
            }
            tolerance = 0;
        }

        var delta = expected - end;
        if (delta > tolerance)
        {
            track.Samples.AppendSilence((int)delta);
            track.Samples.Append(mono);
        }
        else if (delta < -tolerance)
        {
            track.Samples.Append(mono[(int)Math.Min(-delta, mono.Length)..]);
        }
        else
        {
            track.Samples.Append(mono);
        }

        Flush(all: false);
    }

    public void Finish()
    {
        Flush(all: true);
        file.Finish();
    }

    public void Dispose() => file.Dispose();

    private static long Index(TimeSpan pts, TimeSpan origin) =>
        (long)Math.Round((pts - origin).TotalSeconds * SampleRate, MidpointRounding.AwayFromZero);

    private void Flush(bool all)
    {
        var longest = Math.Max(left.Samples.Count, right.Samples.Count);
        var floor = all ? longest : longest - MaxLag;
        left.Samples.AppendSilence(floor - left.Samples.Count);
        right.Samples.AppendSilence(floor - right.Samples.Count);

        var frames = Math.Min(left.Samples.Count, right.Samples.Count);
        const int block = StereoProcessor.BlockSize;
        if (all)
        {
            var pad = (block - frames % block) % block;
            left.Samples.AppendSilence(pad);
            right.Samples.AppendSilence(pad);
            frames += pad;
        }
        else
        {
            frames -= frames % block;
        }
        if (frames <= 0 || (!all && frames < FlushChunk)) return;

        var l = left.Samples.Span[..frames];
        var r = right.Samples.Span[..frames];
        if (processor is not null)
        {
            for (var start = 0; start < frames; start += block)
            {
                processor.Process(l.Slice(start, block), r.Slice(start, block));
            }
        }
        if (OnLevels is { } onLevels)
        {
            float peakL = 0;
            float peakR = 0;
            for (var frame = 0; frame < frames; frame++)
            {
                peakL = MathF.Max(peakL, MathF.Abs(l[frame]));
                peakR = MathF.Max(peakR, MathF.Abs(r[frame]));
            }
            onLevels(peakL, peakR);
        }

        if (interleaved.Length < frames * 2) interleaved = new short[frames * 2];
        for (var frame = 0; frame < frames; frame++)
        {
            interleaved[frame * 2] = (short)(Math.Clamp(l[frame], -1f, 1f) * 32_767);
            interleaved[frame * 2 + 1] = (short)(Math.Clamp(r[frame], -1f, 1f) * 32_767);
        }
        file.Write(interleaved.AsSpan(0, frames * 2));
        file.Flush();

        left.Samples.RemoveFirst(frames);
        right.Samples.RemoveFirst(frames);
        written += frames;
    }
}
