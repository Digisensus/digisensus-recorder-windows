using System.Numerics;

namespace DigisensusRecorder.Audio;

internal static class Decibels
{
    public static float Rms(ReadOnlySpan<float> block)
    {
        float sum = 0;
        foreach (var sample in block) sum += sample * sample;
        return 10 * MathF.Log10(MathF.Max(sum / block.Length, 1e-12f));
    }
}

internal static class VectorMath
{
    public static float Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        var length = Math.Min(a.Length, b.Length);
        var index = 0;
        float sum = 0;
        if (Vector.IsHardwareAccelerated && length >= Vector<float>.Count)
        {
            var total = Vector<float>.Zero;
            for (; index <= length - Vector<float>.Count; index += Vector<float>.Count)
            {
                total += new Vector<float>(a[index..]) * new Vector<float>(b[index..]);
            }
            sum = Vector.Sum(total);
        }
        for (; index < length; index++) sum += a[index] * b[index];
        return sum;
    }
}
