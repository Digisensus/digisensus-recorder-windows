namespace DigisensusRecorder.Audio.Tests;

public class LinearResamplerTests
{
    [Fact]
    public void KeepsLengthAndLevelWhenRaisingTheRate()
    {
        var resampler = new LinearResampler(44_100, 48_000);
        var produced = new List<float>();
        var phase = 0;
        for (var chunk = 0; chunk < 100; chunk++)
        {
            var input = new float[441];
            for (var index = 0; index < input.Length; index++, phase++)
            {
                input[index] = 0.5f * MathF.Sin(phase * 2 * MathF.PI * 440 / 44_100);
            }
            var output = new float[resampler.LongestOutput(input.Length)];
            produced.AddRange(output.AsSpan(0, resampler.Process(input, output)).ToArray());
        }

        Assert.InRange(produced.Count, 47_990, 48_000);
        Assert.InRange(produced.Max(), 0.49f, 0.5f);
        var crossings = 0;
        for (var index = 1; index < produced.Count; index++)
        {
            if (produced[index - 1] < 0 && produced[index] >= 0) crossings++;
        }
        Assert.InRange(crossings, 438, 441);
    }

    [Fact]
    public void HandlesSingleSampleChunks()
    {
        var resampler = new LinearResampler(48_000, 48_000);
        var produced = new List<float>();
        var output = new float[resampler.LongestOutput(1)];
        for (var index = 0; index < 10; index++)
        {
            produced.AddRange(output.AsSpan(0, resampler.Process([index], output)).ToArray());
        }
        Assert.Equal([0f, 1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f], produced);
    }
}
