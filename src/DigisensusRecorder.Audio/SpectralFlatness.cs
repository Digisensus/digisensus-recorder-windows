namespace DigisensusRecorder.Audio;

internal sealed class SpectralFlatness
{
    private const int TransformSize = 512;
    private const int FirstBin = 1;
    private const int LastBin = 42;

    private readonly float[] window;
    private readonly float[] real = new float[TransformSize];
    private readonly float[] imaginary = new float[TransformSize];
    private readonly float[] cosines = new float[TransformSize / 2];
    private readonly float[] sines = new float[TransformSize / 2];
    private readonly int[] reversed = new int[TransformSize];

    public SpectralFlatness(int blockSize)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(blockSize, TransformSize);
        window = new float[blockSize];
        for (var index = 0; index < blockSize; index++)
        {
            window[index] = 0.5f * (1 - MathF.Cos(2 * MathF.PI * index / blockSize));
        }
        for (var index = 0; index < TransformSize / 2; index++)
        {
            var angle = -2 * Math.PI * index / TransformSize;
            cosines[index] = (float)Math.Cos(angle);
            sines[index] = (float)Math.Sin(angle);
        }
        var bits = int.Log2(TransformSize);
        for (var index = 0; index < TransformSize; index++)
        {
            var value = 0;
            for (var bit = 0; bit < bits; bit++)
            {
                if ((index & (1 << bit)) != 0) value |= 1 << (bits - 1 - bit);
            }
            reversed[index] = value;
        }
    }

    public float Of(ReadOnlySpan<float> block)
    {
        Array.Clear(real);
        Array.Clear(imaginary);
        for (var index = 0; index < block.Length; index++)
        {
            real[reversed[index]] = block[index] * window[index];
        }
        Transform();

        float logSum = 0;
        float sum = 0;
        for (var bin = FirstBin; bin <= LastBin; bin++)
        {
            var power = real[bin] * real[bin] + imaginary[bin] * imaginary[bin] + 1e-12f;
            logSum += MathF.Log(power);
            sum += power;
        }
        const int bins = LastBin - FirstBin + 1;
        return MathF.Exp(logSum / bins) / (sum / bins);
    }

    private void Transform()
    {
        for (var size = 2; size <= TransformSize; size *= 2)
        {
            var half = size / 2;
            var step = TransformSize / size;
            for (var start = 0; start < TransformSize; start += size)
            {
                for (var offset = 0; offset < half; offset++)
                {
                    var cosine = cosines[offset * step];
                    var sine = sines[offset * step];
                    var even = start + offset;
                    var odd = even + half;
                    var oddReal = real[odd] * cosine - imaginary[odd] * sine;
                    var oddImaginary = real[odd] * sine + imaginary[odd] * cosine;
                    real[odd] = real[even] - oddReal;
                    imaginary[odd] = imaginary[even] - oddImaginary;
                    real[even] += oddReal;
                    imaginary[even] += oddImaginary;
                }
            }
        }
    }
}
