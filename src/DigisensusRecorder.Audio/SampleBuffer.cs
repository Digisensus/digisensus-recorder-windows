namespace DigisensusRecorder.Audio;

internal sealed class SampleBuffer
{
    private float[] samples = new float[48_000];

    public int Count { get; private set; }

    public Span<float> Span => samples.AsSpan(0, Count);

    public void Append(ReadOnlySpan<float> more)
    {
        Reserve(more.Length);
        more.CopyTo(samples.AsSpan(Count));
        Count += more.Length;
    }

    public void AppendSilence(int count)
    {
        if (count <= 0) return;
        Reserve(count);
        samples.AsSpan(Count, count).Clear();
        Count += count;
    }

    public void RemoveFirst(int count)
    {
        samples.AsSpan(count, Count - count).CopyTo(samples);
        Count -= count;
    }

    private void Reserve(int extra)
    {
        if (Count + extra <= samples.Length) return;
        Array.Resize(ref samples, Math.Max(samples.Length * 2, Count + extra));
    }
}
