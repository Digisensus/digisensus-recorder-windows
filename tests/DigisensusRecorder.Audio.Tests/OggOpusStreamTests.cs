namespace DigisensusRecorder.Audio.Tests;

[Collection(TestRecordingCollection.Name)]
public class OggOpusStreamTests(TestRecording recording)
{
    [Fact]
    public void KnowsTheLengthWithoutDecoding()
    {
        using var stream = new OggOpusStream(recording.Path);
        Assert.Equal(2, stream.Channels);
        Assert.Equal(recording.Frames, stream.Length);
        Assert.Equal(TestRecording.Seconds, stream.Duration, 6);
        Assert.Equal(0, stream.Position);
    }

    [Fact]
    public void ReadingFromTheStartGivesTheSameSamplesAsDecodingTheWholeFile()
    {
        using var stream = new OggOpusStream(recording.Path);
        var expected = recording.Decoded;
        var chunk = new float[2 * 3001];
        var position = 0;
        int frames;
        while ((frames = stream.Read(chunk)) > 0)
        {
            Assert.True(chunk.AsSpan(0, frames * 2).SequenceEqual(expected.AsSpan(position, frames * 2)));
            position += frames * 2;
        }
        Assert.Equal(expected.Length, position);
        Assert.Equal(recording.Frames, stream.Position);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(311)]
    [InlineData(3_839)]
    [InlineData(4_801)]
    [InlineData(48_000 * 30 + 7)]
    [InlineData(48_000 * 59 + 47_000)]
    [InlineData(48_000 * 75)]
    [InlineData(48_000 * 129)]
    [InlineData(48_000 * 130 - 100)]
    public void SeekingContinuesWithTheSamplesFoundThere(long frame)
    {
        using var stream = new OggOpusStream(recording.Path);
        stream.Seek(frame);
        Assert.Equal(frame, stream.Position);

        var chunk = new float[2 * 4800];
        var frames = stream.Read(chunk);
        Assert.Equal(Math.Min(4800, recording.Frames - frame), frames);
        Assert.Equal(frame + frames, stream.Position);
        Assert.True(Difference(chunk.AsSpan(0, frames * 2), recording.Decoded.AsSpan((int)frame * 2, frames * 2)) < 0.05);
    }

    [Fact]
    public void SeekingBackAndForthKeepsFindingTheRightPlace()
    {
        using var stream = new OggOpusStream(recording.Path);
        var random = new Random(7);
        var chunk = new float[2 * 960];
        for (var trial = 0; trial < 60; trial++)
        {
            var frame = random.NextInt64(recording.Frames - 960);
            stream.Seek(frame);
            Assert.Equal(960, stream.Read(chunk));
            Assert.True(Difference(chunk, recording.Decoded.AsSpan((int)frame * 2, chunk.Length)) < 0.05, $"frame {frame}");
        }
    }

    [Fact]
    public void ASoundStartsAtItsExactTimeAfterSeeking()
    {
        using var stream = new OggOpusStream(recording.Path);
        var from = (long)((TestRecording.BurstAt - 0.01) * TestRecording.SampleRate);
        stream.Seek(from);
        var chunk = new float[2 * 2400];
        Assert.Equal(2400, stream.Read(chunk));

        var firstLoud = -1;
        for (var frame = 0; frame < 2400 && firstLoud < 0; frame++)
        {
            if (Math.Abs(chunk[frame * 2]) > 0.1f) firstLoud = frame;
        }
        Assert.InRange(firstLoud, 480 - 48, 480 + 96);
    }

    [Fact]
    public void SeekingPastTheEndReadsNothing()
    {
        using var stream = new OggOpusStream(recording.Path);
        stream.Seek(recording.Frames + 10_000);
        Assert.Equal(recording.Frames, stream.Position);
        Assert.Equal(0, stream.Read(new float[200]));

        stream.Seek(-5);
        Assert.Equal(0, stream.Position);
        Assert.Equal(100, stream.Read(new float[200]));
    }

    [Fact]
    public void AShortRecordingCanBeSoughtToo()
    {
        using var file = new TemporaryFile("short.ogg");
        TestRecording.Write(file.Path, 1.5);
        var expected = TestRecording.Decode(file.Path);

        using var stream = new OggOpusStream(file.Path);
        Assert.Equal(72_000, stream.Length);
        stream.Seek(36_000);
        var chunk = new float[2 * 36_000];
        Assert.Equal(36_000, stream.Read(chunk));
        Assert.Equal(0, stream.Read(chunk));
        Assert.True(Difference(chunk, expected.AsSpan(72_000, 72_000)) < 0.05);
    }

    [Fact]
    public void AMonoRecordingHasOneChannel()
    {
        using var file = new TemporaryFile("mono.ogg");
        TestRecording.Write(file.Path, 2, channels: 1);
        var expected = TestRecording.Decode(file.Path);

        using var stream = new OggOpusStream(file.Path);
        Assert.Equal(1, stream.Channels);
        Assert.Equal(96_000, stream.Length);
        var all = new float[96_000];
        Assert.Equal(96_000, stream.Read(all));
        Assert.True(all.AsSpan().SequenceEqual(expected));
    }

    [Fact]
    public void ARecordingCutOffInTheMiddleStillPlaysWhatIsThere()
    {
        using var file = new TemporaryFile("cut.ogg");
        var bytes = File.ReadAllBytes(recording.Path);
        File.WriteAllBytes(file.Path, bytes.AsSpan(0, bytes.Length * 2 / 3).ToArray());

        using var stream = new OggOpusStream(file.Path);
        Assert.InRange(stream.Length, 48_000, recording.Frames - 48_000);
        stream.Seek(stream.Length - 4800);
        var chunk = new float[2 * 9600];
        Assert.Equal(4800, stream.Read(chunk));
        Assert.Equal(0, stream.Read(chunk));
    }

    [Fact]
    public void RejectsAFileThatIsNotOggOpusAndLetsGoOfIt()
    {
        using var file = new TemporaryFile("not-opus.ogg");
        File.WriteAllText(file.Path, "hello");
        Assert.Throws<OggOpusException>(() => new OggOpusStream(file.Path));
        File.Delete(file.Path);
        Assert.False(File.Exists(file.Path));
    }

    internal static double Difference(ReadOnlySpan<float> actual, ReadOnlySpan<float> expected)
    {
        Assert.Equal(expected.Length, actual.Length);
        double error = 0;
        double energy = 0;
        for (var index = 0; index < expected.Length; index++)
        {
            var difference = actual[index] - expected[index];
            error += difference * difference;
            energy += expected[index] * expected[index];
        }
        return Math.Sqrt(error / Math.Max(energy, 1e-3));
    }
}
