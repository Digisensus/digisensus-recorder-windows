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
        var encoder = new OggOpusEncoder(file.Path, 2, RecordingFile.OpusBitrate);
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
        var encoder = new OggOpusEncoder(file.Path, 2, RecordingFile.OpusBitrate);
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
        var encoder = new OggOpusEncoder(file.Path, 2, RecordingFile.OpusBitrate);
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
        Assert.True(new FileInfo(file.Path).Length < 30 * RecordingFile.OpusBitrate / 8 * 2);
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
        var encoder = new OggOpusEncoder(stereo.Path, 2, RecordingFile.OpusBitrate);
        encoder.Append(interleaved);
        encoder.Finish();

        OggOpusChannels.Extract(stereo.Path, 0, left.Path);
        OggOpusChannels.Extract(stereo.Path, 1, right.Path);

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

        Assert.Throws<OggOpusException>(() => OggOpusChannels.Extract(stereo.Path, 2, right.Path));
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
