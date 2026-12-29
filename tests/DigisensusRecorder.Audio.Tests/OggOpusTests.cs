namespace DigisensusRecorder.Audio.Tests;

public class OggOpusTests
{
    [Fact]
    public void StereoRoundTripKeepsLengthAndChannels()
    {
        using var file = new TemporaryFile("opus-test.ogg");

        const int frames = 72_000;
        var interleaved = new float[frames * 2];
        for (var frame = 0; frame < frames; frame++)
        {
            interleaved[frame * 2] = 0.5f * MathF.Sin(frame * 2 * MathF.PI * 440 / 48_000);
        }
        var encoder = new OggOpusEncoder(file.Path, 2, 64_000);
        encoder.Append(interleaved);
        encoder.Finish();

        var duration = OggOpusDecoder.Duration(file.Path);
        Assert.NotNull(duration);
        Assert.True(Math.Abs(duration.Value - 1.5) < 0.001);

        var decodedFrames = 0;
        float leftEnergy = 0;
        float rightEnergy = 0;
        var info = OggOpusDecoder.Decode(file.Path, (samples, count) =>
        {
            decodedFrames += count;
            for (var frame = 0; frame < count; frame++)
            {
                leftEnergy += samples[frame * 2] * samples[frame * 2];
                rightEnergy += samples[frame * 2 + 1] * samples[frame * 2 + 1];
            }
        });
        Assert.Equal(2, info.Channels);
        Assert.Equal(255, info.Family);
        Assert.Equal(2, info.Streams);
        Assert.Equal(0, info.Coupled);
        Assert.Equal(new byte[] { 0, 1 }, info.Mapping);
        Assert.Equal(frames, decodedFrames);
        Assert.True(leftEnergy > 1000);
        Assert.True(rightEnergy < leftEnergy / 1000);
    }

    [Fact]
    public void EachBitrateGivesItsSizeAndACopyCanBeSmaller()
    {
        var random = new Random(7);
        var noise = new float[48_000 * 2 * 5];
        for (var index = 0; index < noise.Length; index++) noise[index] = (float)(random.NextDouble() - 0.5) * 0.4f;
        foreach (var bitrate in new[] { 32_000, 64_000, 128_000, 256_000 })
        {
            using var file = new TemporaryFile("opus-bitrate.ogg");
            using var copy = new TemporaryFile("opus-copy.ogg");
            var encoder = new OggOpusEncoder(file.Path, 2, bitrate);
            encoder.Append(noise);
            encoder.Finish();
            Assert.InRange(new FileInfo(file.Path).Length * 8 / 5.0, bitrate * 0.7, bitrate * 1.5);

            OggOpusCopy.Write(file.Path, copy.Path, 24_000);
            Assert.True(new FileInfo(copy.Path).Length < new FileInfo(file.Path).Length);
            Assert.Equal(5.0, OggOpusDecoder.Duration(copy.Path)!.Value, 6);
            Assert.Equal(2, OggOpusDecoder.Decode(copy.Path, (_, _) => { }).Channels);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9)]
    [InlineData(255)]
    public void RefusesChannelCountsItCannotEncode(int channels)
    {
        var path = Path.Combine(Path.GetTempPath(), $"channels-{Guid.NewGuid()}.ogg");
        Assert.Throws<OggOpusException>(() => new OggOpusEncoder(path, channels, 64_000));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void ACancelledCopyLeavesNoFile()
    {
        using var file = new TemporaryFile("opus-cancel.ogg");
        var encoder = new OggOpusEncoder(file.Path, 2, 64_000);
        encoder.Append(new float[48_000 * 2]);
        encoder.Finish();
        var copy = Path.Combine(Path.GetTempPath(), $"copy-{Guid.NewGuid()}.ogg");
        Assert.ThrowsAny<OperationCanceledException>(() => OggOpusCopy.Write(file.Path, copy, 24_000, new CancellationToken(canceled: true)));
        Assert.False(File.Exists(copy));
    }

    [Fact]
    public void RejectsAFileThatIsNotOggOpus()
    {
        using var file = new TemporaryFile("not-opus.ogg");
        File.WriteAllText(file.Path, "hello");
        Assert.Null(OggOpusDecoder.Duration(file.Path));
        Assert.Throws<OggOpusException>(() => OggOpusDecoder.Decode(file.Path, (_, _) => { }));
    }

    [Fact]
    public void AppendingInSmallPiecesGivesTheSameLength()
    {
        using var file = new TemporaryFile("opus-pieces.ogg");

        const int frames = 100_003;
        var encoder = new OggOpusEncoder(file.Path, 2, 64_000);
        var piece = new float[2 * 777];
        var remaining = frames;
        var phase = 0;
        while (remaining > 0)
        {
            var count = Math.Min(777, remaining);
            for (var frame = 0; frame < count; frame++, phase++)
            {
                piece[frame * 2] = 0.3f * MathF.Sin(phase * 2 * MathF.PI * 300 / 48_000);
                piece[frame * 2 + 1] = 0.3f * MathF.Sin(phase * 2 * MathF.PI * 700 / 48_000);
            }
            encoder.Append(piece.AsSpan(0, count * 2));
            remaining -= count;
        }
        encoder.Finish();

        var decodedFrames = 0;
        OggOpusDecoder.Decode(file.Path, (_, count) => decodedFrames += count);
        Assert.Equal(frames, decodedFrames);
        Assert.Equal(frames / 48_000.0, OggOpusDecoder.Duration(file.Path)!.Value, 6);
    }

    [Fact]
    public void LongFileSpansManyPagesAndEveryPageIsValid()
    {
        using var file = new TemporaryFile("opus-long.ogg");

        const int frames = 48_000 * 30;
        var encoder = new OggOpusEncoder(file.Path, 2, 64_000);
        var second = new float[48_000 * 2];
        var random = new Random(7);
        for (var index = 0; index < second.Length; index++) second[index] = (float)(random.NextDouble() - 0.5) * 0.2f;
        for (var index = 0; index < 30; index++) encoder.Append(second);
        encoder.Finish();

        var pages = 0;
        var endsStream = false;
        long lastGranule = 0;
        OggPageReader.Read(file.Path, (page, _) =>
        {
            pages++;
            endsStream = page.EndsStream;
            lastGranule = page.Granule;
        });
        Assert.True(pages > 10);
        Assert.True(endsStream);
        Assert.True(lastGranule > frames);
        Assert.Equal(30.0, OggOpusDecoder.Duration(file.Path)!.Value, 6);
        Assert.True(new FileInfo(file.Path).Length < 30 * 64_000 / 8 * 2);
    }
}

public class OggOpusChannelTests
{
    [Fact]
    public void ExtractsOneSideAsAMonoFile()
    {
        using var stereo = new TemporaryFile("both.ogg");
        using var left = new TemporaryFile("left.ogg");
        using var right = new TemporaryFile("right.ogg");

        const int frames = 96_000;
        var interleaved = new float[frames * 2];
        var tone = Tones.Tone(440, 0.5, 2);
        for (var frame = 0; frame < frames; frame++) interleaved[frame * 2] = tone[frame];
        var encoder = new OggOpusEncoder(stereo.Path, 2, 64_000);
        encoder.Append(interleaved);
        encoder.Finish();

        OggOpusChannels.Extract(stereo.Path, 0, left.Path, 32_000);
        OggOpusChannels.Extract(stereo.Path, 1, right.Path, 32_000);

        float leftEnergy = 0;
        float rightEnergy = 0;
        var leftInfo = OggOpusDecoder.Decode(left.Path, (samples, _) => { foreach (var sample in samples) leftEnergy += sample * sample; });
        var rightInfo = OggOpusDecoder.Decode(right.Path, (samples, _) => { foreach (var sample in samples) rightEnergy += sample * sample; });
        Assert.Equal(1, leftInfo.Channels);
        Assert.Equal(1, rightInfo.Channels);
        Assert.Equal(2.0, OggOpusDecoder.Duration(left.Path)!.Value, 6);
        Assert.Equal(2.0, OggOpusDecoder.Duration(right.Path)!.Value, 6);
        Assert.True(leftEnergy > 1000);
        Assert.True(rightEnergy < leftEnergy / 1000);

        Assert.Throws<OggOpusException>(() => OggOpusChannels.Extract(stereo.Path, 2, right.Path, 32_000));
        Assert.False(File.Exists(right.Path));
    }

    [Fact]
    public void TheChimeIsShortAndQuiet()
    {
        var chime = Tones.Chime();
        Assert.Equal(43_200, chime.Length);
        Assert.InRange(chime.Max(MathF.Abs), 0.05f, 0.2f);
    }
}
