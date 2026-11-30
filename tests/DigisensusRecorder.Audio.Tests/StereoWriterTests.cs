namespace DigisensusRecorder.Audio.Tests;

public class StereoWriterTests
{
    private static float[] Tone(int frames, float amplitude = 0.5f)
    {
        var samples = new float[frames];
        for (var frame = 0; frame < frames; frame++) samples[frame] = amplitude * MathF.Sin(frame * 2 * MathF.PI * 440 / 48_000);
        return samples;
    }

    private static (float[] Left, float[] Right) ReadChannels(string path)
    {
        using var reader = new WavReader(path);
        Assert.Equal(48_000, reader.SampleRate);
        Assert.Equal(2, reader.Channels);
        var interleaved = new float[reader.Frames * 2];
        Assert.Equal(reader.Frames, reader.Read(interleaved));
        var left = new float[reader.Frames];
        var right = new float[reader.Frames];
        for (var frame = 0; frame < reader.Frames; frame++)
        {
            left[frame] = interleaved[frame * 2];
            right[frame] = interleaved[frame * 2 + 1];
        }
        return (left, right);
    }

    private static int FirstLoudFrame(float[] samples) => Array.FindIndex(samples, sample => MathF.Abs(sample) > 0.01f);

    [Fact]
    public void ChannelsStartingAtDifferentTimesAreAlignedByTimestamp()
    {
        using var file = new TemporaryFile("align.capture.wav");
        var writer = new StereoWriter(file.Path, null);
        var start = TimeSpan.FromSeconds(1_000);
        var chunk = Tone(4_800);
        for (var index = 0; index < 20; index++)
        {
            writer.Append(chunk, start + TimeSpan.FromSeconds(index * 0.1), StereoChannel.Left);
            writer.Append(chunk, start + TimeSpan.FromSeconds(0.5 + index * 0.1), StereoChannel.Right);
        }
        writer.Finish();

        var (left, right) = ReadChannels(file.Path);
        Assert.Equal(0, left.Length % StereoProcessor.BlockSize);
        Assert.InRange(left.Length, 120_000, 120_000 + StereoProcessor.BlockSize);
        Assert.InRange(FirstLoudFrame(left), 0, 20);
        Assert.InRange(FirstLoudFrame(right), 24_000, 24_020);
    }

    [Fact]
    public void AGapInOneChannelIsFilledWithSilence()
    {
        using var file = new TemporaryFile("gap.capture.wav");
        var writer = new StereoWriter(file.Path, null);
        var start = TimeSpan.FromSeconds(50);
        var chunk = Tone(4_800);
        for (var index = 0; index < 30; index++)
        {
            writer.Append(chunk, start + TimeSpan.FromSeconds(index * 0.1), StereoChannel.Right);
            if (index is < 5 or >= 20) writer.Append(chunk, start + TimeSpan.FromSeconds(index * 0.1), StereoChannel.Left);
        }
        writer.Finish();

        var (left, right) = ReadChannels(file.Path);
        Assert.InRange(left.Length, 144_000, 144_000 + StereoProcessor.BlockSize);
        Assert.True(left[..24_000].Max() > 0.4f);
        Assert.Equal(0f, left[24_100..95_900].Max(MathF.Abs));
        Assert.True(left[96_100..140_000].Max() > 0.4f);
        Assert.True(right[60_000..80_000].Max() > 0.4f);
    }

    [Fact]
    public void ASilentChannelDoesNotHoldBackTheOther()
    {
        using var file = new TemporaryFile("one-sided.capture.wav");
        var writer = new StereoWriter(file.Path, null);
        var chunk = Tone(4_800);
        for (var index = 0; index < 100; index++)
        {
            writer.Append(chunk, TimeSpan.FromSeconds(index * 0.1), StereoChannel.Right);
        }
        using (var partial = new WavReader(file.Path))
        {
            Assert.True(partial.Frames >= 48_000 * 7);
        }
        writer.Finish();

        var (left, right) = ReadChannels(file.Path);
        Assert.Equal(480_000, right.Length);
        Assert.Equal(0f, left.Max(MathF.Abs));
        Assert.True(right.Max() > 0.4f);
    }

    [Fact]
    public void ReportsLevelsAndSpeechSeconds()
    {
        using var file = new TemporaryFile("levels.capture.wav");
        var writer = new StereoWriter(file.Path, new StereoProcessor(levelling: false, gate: false));
        float peakLeft = 0;
        float peakRight = 0;
        writer.OnLevels = (l, r) =>
        {
            peakLeft = MathF.Max(peakLeft, l);
            peakRight = MathF.Max(peakRight, r);
        };
        var random = new Random(3);
        var noise = new float[4_800];
        var quiet = new float[4_800];
        for (var index = 0; index < 50; index++)
        {
            var loud = index % 10 >= 5;
            for (var sample = 0; sample < noise.Length; sample++)
            {
                noise[sample] = loud ? (float)(random.NextDouble() - 0.5) * 0.4f : (float)(random.NextDouble() - 0.5) * 0.0002f;
            }
            writer.Append(noise, TimeSpan.FromSeconds(index * 0.1), StereoChannel.Left);
            writer.Append(quiet, TimeSpan.FromSeconds(index * 0.1), StereoChannel.Right);
        }
        writer.Finish();

        Assert.InRange(peakLeft, 0.15f, 0.21f);
        Assert.Equal(0f, peakRight);
        Assert.NotNull(writer.SpeechSeconds);
        Assert.InRange(writer.SpeechSeconds.Value.Left, 1.5, 4.0);
        Assert.Equal(0, writer.SpeechSeconds.Value.Right);
    }
}
