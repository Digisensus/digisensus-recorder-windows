using System.Numerics;

namespace DigisensusRecorder.Audio;

public sealed class TimeStretcher
{
    public const int Window = 960;
    public const int Hop = Window / 2;
    private const int Reach = 720;
    private const int Coarse = 4;
    private const int Fine = 3;
    private const float Silence = 1e-7f;

    private static readonly float[] Shape = HannWindow();

    private readonly int channels;
    private readonly float[][] input;
    private readonly float[][] tail;
    private readonly long[] chosen;
    private readonly float[] ready;
    private readonly float[] coarseTarget = new float[Window / Coarse];
    private readonly float[] coarseRegion = new float[(2 * Reach + Window) / Coarse + 1];
    private long inputStart;
    private int inputCount;
    private long realEnd;
    private bool finished;
    private double ideal;
    private long previousCenter;
    private bool hasPrevious;
    private int readyIndex = Hop;
    private double readyPosition;
    private double readyRate = 1;
    private double rate = 1;

    public TimeStretcher(int channels)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(channels, 1);
        this.channels = channels;
        input = new float[channels][];
        tail = new float[channels][];
        chosen = new long[channels];
        for (var channel = 0; channel < channels; channel++)
        {
            input[channel] = new float[Window * 16];
            tail[channel] = new float[Hop];
        }
        ready = new float[Hop * channels];
    }

    public double Rate
    {
        get => rate;
        set => rate = Math.Clamp(value, 0.25, 4);
    }

    public double InputPosition => readyIndex < Hop ? readyPosition + readyIndex * readyRate : ideal;

    public bool IsFinished => finished && readyIndex >= Hop && Math.Round(ideal) >= realEnd;

    public void Reset()
    {
        inputStart = 0;
        inputCount = 0;
        realEnd = 0;
        finished = false;
        ideal = 0;
        hasPrevious = false;
        readyIndex = Hop;
        foreach (var samples in tail) samples.AsSpan().Clear();
    }

    public void Write(ReadOnlySpan<float> interleaved)
    {
        if (finished) return;
        var frames = interleaved.Length / channels;
        Reserve(frames);
        for (var channel = 0; channel < channels; channel++)
        {
            var samples = input[channel].AsSpan(inputCount, frames);
            for (var frame = 0; frame < frames; frame++) samples[frame] = interleaved[frame * channels + channel];
        }
        inputCount += frames;
        realEnd += frames;
    }

    public void Finish()
    {
        if (finished) return;
        finished = true;
        var padding = 2 * (Reach + Window) + Hop;
        Reserve(padding);
        foreach (var samples in input) samples.AsSpan(inputCount, padding).Clear();
        inputCount += padding;
    }

    public int Read(Span<float> interleaved)
    {
        var wanted = interleaved.Length / channels;
        var written = 0;
        while (written < wanted)
        {
            if (readyIndex >= Hop && !MakeHop()) break;
            var count = Math.Min(Hop - readyIndex, wanted - written);
            ready.AsSpan(readyIndex * channels, count * channels).CopyTo(interleaved[(written * channels)..]);
            readyIndex += count;
            written += count;
        }
        return written;
    }

    private bool MakeHop()
    {
        var center = (long)Math.Round(ideal);
        if (finished && center >= realEnd) return false;
        var needed = center + Reach + Window;
        if (hasPrevious) needed = Math.Max(needed, previousCenter + Reach + Hop + Window);
        if (inputStart + inputCount < needed) return false;

        var low = Math.Max(inputStart, center - Reach);
        var high = center + Reach;
        for (var channel = 0; channel < channels; channel++)
        {
            var samples = input[channel];
            long pick;
            if (!hasPrevious)
            {
                pick = center;
            }
            else
            {
                var target = chosen[channel] + Hop;
                pick = target >= low && target <= high ? target : BestMatch(samples, target, low, high, center);
            }
            var block = samples.AsSpan((int)(pick - inputStart), Window);
            var kept = tail[channel];
            for (var frame = 0; frame < Hop; frame++)
            {
                ready[frame * channels + channel] = kept[frame] + block[frame] * Shape[frame];
                kept[frame] = block[Hop + frame] * Shape[Hop + frame];
            }
            chosen[channel] = pick;
        }

        readyIndex = 0;
        readyPosition = ideal;
        readyRate = rate;
        previousCenter = center;
        hasPrevious = true;
        ideal += Hop * rate;
        Forget();
        return true;
    }

    private long BestMatch(float[] samples, long target, long low, long high, long center)
    {
        var wanted = samples.AsSpan((int)(target - inputStart), Window);
        if (Dot(wanted, wanted) < Silence) return center;

        var region = samples.AsSpan((int)(low - inputStart), (int)(high - low) + Window);
        var coarseCount = Thin(wanted, coarseTarget);
        var regionCount = Thin(region, coarseRegion);
        var coarseWanted = coarseTarget.AsSpan(0, coarseCount);

        var best = center;
        var bestScore = Score(wanted, samples.AsSpan((int)(center - inputStart), Window));
        var coarseBest = -1;
        var coarseBestScore = float.NegativeInfinity;
        for (var offset = 0; offset + coarseCount <= regionCount; offset++)
        {
            var score = Score(coarseWanted, coarseRegion.AsSpan(offset, coarseCount));
            if (score > coarseBestScore)
            {
                coarseBestScore = score;
                coarseBest = offset;
            }
        }
        if (coarseBest < 0) return best;

        var around = low + coarseBest * Coarse;
        for (var candidate = Math.Max(low, around - Fine); candidate <= Math.Min(high, around + Fine); candidate++)
        {
            var score = Score(wanted, samples.AsSpan((int)(candidate - inputStart), Window));
            if (score > bestScore)
            {
                bestScore = score;
                best = candidate;
            }
        }
        return best;
    }

    private static float Score(ReadOnlySpan<float> wanted, ReadOnlySpan<float> candidate) =>
        Dot(wanted, candidate) / MathF.Sqrt(Dot(candidate, candidate) + Silence);

    private static int Thin(ReadOnlySpan<float> samples, float[] thinned)
    {
        var count = samples.Length / Coarse;
        for (var index = 0; index < count; index++)
        {
            var group = samples.Slice(index * Coarse, Coarse);
            thinned[index] = group[0] + group[1] + group[2] + group[3];
        }
        return count;
    }

    private static float Dot(ReadOnlySpan<float> left, ReadOnlySpan<float> right)
    {
        var sum = 0f;
        var index = 0;
        if (Vector.IsHardwareAccelerated)
        {
            var total = Vector<float>.Zero;
            for (; index <= left.Length - Vector<float>.Count; index += Vector<float>.Count)
            {
                total += new Vector<float>(left[index..]) * new Vector<float>(right[index..]);
            }
            sum = Vector.Sum(total);
        }
        for (; index < left.Length; index++) sum += left[index] * right[index];
        return sum;
    }

    private void Forget()
    {
        var keepFrom = (long)Math.Round(ideal) - Reach;
        foreach (var pick in chosen) keepFrom = Math.Min(keepFrom, pick + Hop);
        var drop = (int)Math.Min(inputCount, keepFrom - inputStart);
        if (drop <= 0) return;
        foreach (var samples in input) samples.AsSpan(drop, inputCount - drop).CopyTo(samples);
        inputStart += drop;
        inputCount -= drop;
    }

    private void Reserve(int frames)
    {
        if (inputCount + frames <= input[0].Length) return;
        var capacity = Math.Max(input[0].Length * 2, inputCount + frames);
        for (var channel = 0; channel < channels; channel++) Array.Resize(ref input[channel], capacity);
    }

    private static float[] HannWindow()
    {
        var shape = new float[Window];
        for (var index = 0; index < Window; index++) shape[index] = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * index / Window));
        return shape;
    }
}
