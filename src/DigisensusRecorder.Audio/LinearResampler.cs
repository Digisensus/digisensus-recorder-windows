namespace DigisensusRecorder.Audio;

public sealed class LinearResampler
{
    private readonly double step;
    private double position;
    private float previous;

    public LinearResampler(int inputRate, int outputRate)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(inputRate);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(outputRate);
        step = inputRate / (double)outputRate;
    }

    public int LongestOutput(int inputFrames) => (int)(inputFrames / step) + 2;

    public int Process(ReadOnlySpan<float> input, Span<float> output)
    {
        var written = 0;
        while (true)
        {
            var index = (int)Math.Floor(position);
            if (index + 1 > input.Length - 1) break;
            var fraction = (float)(position - index);
            var before = index < 0 ? previous : input[index];
            output[written++] = before + (input[index + 1] - before) * fraction;
            position += step;
        }
        if (input.Length > 0) previous = input[^1];
        position -= input.Length;
        return written;
    }
}
