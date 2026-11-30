namespace DigisensusRecorder.Audio.Tests;

public class TimeStretcherTests
{
    private const int SampleRate = 48_000;

    [Fact]
    public void AtNormalSpeedTheSoundComesOutUnchanged()
    {
        var random = new Random(3);
        var input = new float[2 * SampleRate];
        for (var index = 0; index < input.Length; index++) input[index] = (float)(random.NextDouble() - 0.5);

        var output = Stretch(input, 2, 1);

        Assert.InRange(output.Length / 2, SampleRate, SampleRate + TimeStretcher.Hop);
        for (var index = TimeStretcher.Hop * 2; index < input.Length; index++)
        {
            Assert.True(Math.Abs(output[index] - input[index]) < 1e-5, $"sample {index}");
        }
    }

    [Theory]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2)]
    public void FasterSpeedsGiveProportionallyLessSound(double rate)
    {
        var input = Tone(200, 0.5f, 4);
        var output = Stretch(input, 1, rate);
        Assert.InRange(output.Length, 4 * SampleRate / rate - TimeStretcher.Hop, 4 * SampleRate / rate + TimeStretcher.Hop);
    }

    [Theory]
    [InlineData(1.25, 110)]
    [InlineData(1.5, 110)]
    [InlineData(2, 110)]
    [InlineData(1.25, 200)]
    [InlineData(1.5, 200)]
    [InlineData(2, 200)]
    [InlineData(1.5, 437)]
    [InlineData(2, 1_000)]
    public void AVoiceKeepsItsPitchAndLoudness(double rate, double frequency)
    {
        var output = Stretch(Tone(frequency, 0.5f, 4), 1, rate);
        var steady = output.AsSpan(SampleRate / 10, output.Length - SampleRate / 5);

        Assert.InRange(Frequency(steady), frequency * 0.99, frequency * 1.01);
        for (var start = 0; start + 960 <= steady.Length; start += 960)
        {
            Assert.InRange(Loudness(steady.Slice(start, 960)), 0.5 / Math.Sqrt(2) * 0.9, 0.5 / Math.Sqrt(2) * 1.1);
        }
    }

    [Fact]
    public void EachSideIsFittedOnItsOwn()
    {
        var them = Tone(173, 0.5f, 3);
        var me = Tone(311, 0.3f, 3);
        var input = new float[them.Length * 2];
        for (var frame = 0; frame < them.Length; frame++)
        {
            input[frame * 2] = them[frame];
            input[frame * 2 + 1] = me[frame];
        }

        var output = Stretch(input, 2, 1.5);
        var frames = output.Length / 2;
        var left = new float[frames];
        var right = new float[frames];
        for (var frame = 0; frame < frames; frame++)
        {
            left[frame] = output[frame * 2];
            right[frame] = output[frame * 2 + 1];
        }

        var steady = new Range(SampleRate / 10, frames - SampleRate / 10);
        Assert.InRange(Frequency(left.AsSpan(steady)), 173 * 0.99, 173 * 1.01);
        Assert.InRange(Frequency(right.AsSpan(steady)), 311 * 0.99, 311 * 1.01);
        for (var start = SampleRate / 10; start + 960 <= frames - SampleRate / 10; start += 960)
        {
            Assert.InRange(Loudness(left.AsSpan(start, 960)), 0.5 / Math.Sqrt(2) * 0.9, 0.5 / Math.Sqrt(2) * 1.1);
            Assert.InRange(Loudness(right.AsSpan(start, 960)), 0.3 / Math.Sqrt(2) * 0.9, 0.3 / Math.Sqrt(2) * 1.1);
        }
    }

    [Fact]
    public void TheResultDoesNotDependOnHowTheSoundArrives()
    {
        var random = new Random(11);
        var input = Tone(150, 0.4f, 2);
        for (var index = 0; index < input.Length; index++) input[index] += (float)(random.NextDouble() - 0.5) * 0.1f;

        var whole = Stretch(input, 1, 1.5, writeFrames: input.Length, readFrames: 4096);
        var pieces = Stretch(input, 1, 1.5, writeFrames: 137, readFrames: 331);
        Assert.Equal(whole, pieces);
    }

    [Fact]
    public void ReportsWhereInTheInputTheNextOutputComesFrom()
    {
        var stretcher = new TimeStretcher(1) { Rate = 2 };
        stretcher.Write(Tone(200, 0.5f, 3));
        var output = new float[SampleRate / 2];
        Assert.Equal(output.Length, stretcher.Read(output));
        Assert.Equal(SampleRate, stretcher.InputPosition, 0);

        stretcher.Rate = 1;
        Assert.Equal(output.Length, stretcher.Read(output));
        Assert.InRange(stretcher.InputPosition, SampleRate * 1.5 - TimeStretcher.Hop, SampleRate * 1.5 + TimeStretcher.Hop);
        Assert.False(stretcher.IsFinished);
    }

    [Fact]
    public void ResetStartsAfresh()
    {
        var stretcher = new TimeStretcher(1) { Rate = 1.5 };
        var input = Tone(200, 0.5f, 1);
        stretcher.Write(input);
        stretcher.Finish();
        var first = Drain(stretcher, 1, 500);
        Assert.True(stretcher.IsFinished);

        stretcher.Reset();
        Assert.False(stretcher.IsFinished);
        Assert.Equal(0, stretcher.InputPosition);
        stretcher.Write(input);
        stretcher.Finish();
        Assert.Equal(first, Drain(stretcher, 1, 500));
    }

    private static float[] Stretch(float[] interleaved, int channels, double rate, int writeFrames = 2048, int readFrames = 960)
    {
        var stretcher = new TimeStretcher(channels) { Rate = rate };
        var output = new List<float>();
        var chunk = new float[readFrames * channels];
        var written = 0;
        while (true)
        {
            var frames = stretcher.Read(chunk);
            output.AddRange(chunk.AsSpan(0, frames * channels));
            if (frames > 0) continue;
            if (stretcher.IsFinished) break;
            if (written >= interleaved.Length)
            {
                stretcher.Finish();
                continue;
            }
            var count = Math.Min(writeFrames * channels, interleaved.Length - written);
            stretcher.Write(interleaved.AsSpan(written, count));
            written += count;
        }
        return output.ToArray();
    }

    private static float[] Drain(TimeStretcher stretcher, int channels, int readFrames)
    {
        var output = new List<float>();
        var chunk = new float[readFrames * channels];
        int frames;
        while ((frames = stretcher.Read(chunk)) > 0) output.AddRange(chunk.AsSpan(0, frames * channels));
        return output.ToArray();
    }

    private static float[] Tone(double frequency, float amplitude, double seconds) => Tones.Tone(frequency, amplitude, seconds);

    private static double Frequency(ReadOnlySpan<float> samples)
    {
        var crossings = 0;
        for (var index = 1; index < samples.Length; index++)
        {
            if (samples[index - 1] < 0 && samples[index] >= 0) crossings++;
        }
        return crossings * (double)SampleRate / samples.Length;
    }

    private static double Loudness(ReadOnlySpan<float> samples)
    {
        double energy = 0;
        foreach (var sample in samples) energy += sample * sample;
        return Math.Sqrt(energy / samples.Length);
    }
}
