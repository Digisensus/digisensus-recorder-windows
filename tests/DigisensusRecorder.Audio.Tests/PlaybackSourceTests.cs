namespace DigisensusRecorder.Audio.Tests;

[Collection(TestRecordingCollection.Name)]
public class PlaybackSourceTests(TestRecording recording)
{
    private const int SampleRate = 48_000;

    [Fact]
    public void PlaysTheWholeRecordingAtNormalSpeed()
    {
        using var source = new PlaybackSource(recording.Path);
        Assert.Equal(TestRecording.Seconds, source.Duration, 6);
        Assert.Equal(0, source.Position);

        var expected = recording.Decoded;
        var chunk = new float[2 * 4800];
        long total = 0;
        int frames;
        while ((frames = source.Read(chunk)) > 0)
        {
            if (total >= TimeStretcher.Hop && total + frames <= recording.Frames)
            {
                Assert.True(OggOpusStreamTests.Difference(chunk.AsSpan(0, frames * 2), expected.AsSpan((int)total * 2, frames * 2)) < 1e-4);
            }
            total += frames;
        }
        Assert.InRange(total, recording.Frames, recording.Frames + TimeStretcher.Hop);
        Assert.True(source.HasEnded);
        Assert.Equal(TestRecording.Seconds, source.Position, 6);
    }

    [Theory]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2)]
    public void AFasterSpeedFinishesSoonerAndKeepsThePitch(double rate)
    {
        using var source = new PlaybackSource(recording.Path) { Rate = rate };
        var chunk = new float[2 * SampleRate];
        long total = 0;
        int frames;
        while ((frames = source.Read(chunk)) > 0)
        {
            if (total == SampleRate * 10)
            {
                Assert.InRange(Crossings(chunk, 0), TestRecording.ThemFrequency - 2, TestRecording.ThemFrequency + 2);
            }
            if (total == SampleRate * 60)
            {
                Assert.InRange(Crossings(chunk, 1), TestRecording.MeFrequency - 3, TestRecording.MeFrequency + 3);
            }
            total += frames;
        }
        Assert.InRange(total, recording.Frames / rate - TimeStretcher.Hop, recording.Frames / rate + TimeStretcher.Hop);
        Assert.True(source.HasEnded);
    }

    [Fact]
    public void ThePositionFollowsTheSpeed()
    {
        using var source = new PlaybackSource(recording.Path) { Rate = 1.5 };
        var chunk = new float[2 * SampleRate];
        Assert.Equal(SampleRate, source.Read(chunk));
        Assert.Equal(1.5, source.Position, 2);
        Assert.Equal(1.5 - 0.15, source.PositionHeard(4800), 2);

        source.Rate = 2;
        Assert.Equal(SampleRate, source.Read(chunk));
        Assert.Equal(3.5, source.Position, 1);
        Assert.Equal(0, new PlaybackSource(recording.Path).PositionHeard(4800));
    }

    [Fact]
    public void SeekingMovesToThatMoment()
    {
        using var source = new PlaybackSource(recording.Path);
        source.Seek(TestRecording.BurstAt);
        Assert.Equal(TestRecording.BurstAt, source.Position, 6);

        var chunk = new float[2 * 4800];
        Assert.Equal(4800, source.Read(chunk));
        Assert.True(Peak(chunk, 0) > 0.3f);
        Assert.Equal(TestRecording.BurstAt + 0.1, source.Position, 3);

        source.Seek(TestRecording.BurstAt - 5);
        Assert.Equal(4800, source.Read(chunk));
        Assert.True(Peak(chunk, 0) < 0.01f);
        Assert.True(Peak(chunk, 1) > TestRecording.MeLevel * 0.8f);
    }

    [Fact]
    public void SeekingIsLimitedToTheRecording()
    {
        using var source = new PlaybackSource(recording.Path);
        source.Seek(-3);
        Assert.Equal(0, source.Position);
        source.Seek(TestRecording.Seconds + 50);
        Assert.Equal(TestRecording.Seconds, source.Position, 6);
        Assert.Equal(0, source.Read(new float[960]));
        Assert.True(source.HasEnded);
    }

    [Fact]
    public void AfterTheEndItCanPlayAgain()
    {
        using var source = new PlaybackSource(recording.Path);
        source.Seek(TestRecording.Seconds - 0.5);
        var chunk = new float[2 * SampleRate];
        Assert.InRange(source.Read(chunk), SampleRate / 2, SampleRate / 2 + TimeStretcher.Hop);
        Assert.True(source.HasEnded);

        source.Seek(0);
        Assert.False(source.HasEnded);
        Assert.Equal(SampleRate, source.Read(chunk));
        Assert.True(Peak(chunk, 0) > TestRecording.ThemLevel * 0.8f);
    }

    [Theory]
    [InlineData(ChannelMode.Both, true, true)]
    [InlineData(ChannelMode.Them, true, false)]
    [InlineData(ChannelMode.Me, false, true)]
    public void ListeningToOneSideSilencesTheOther(ChannelMode mode, bool hearThem, bool hearMe)
    {
        using var file = new TemporaryFile("both-talk.ogg");
        WriteBothTalking(file.Path);
        using var source = new PlaybackSource(file.Path) { ChannelMode = mode };
        Assert.Equal(mode, source.ChannelMode);

        var chunk = new float[2 * SampleRate];
        Assert.Equal(SampleRate, source.Read(chunk));
        var later = chunk.AsSpan(SampleRate);
        Assert.Equal(hearThem, Peak(later, 0) > 0.2f);
        Assert.Equal(hearMe, Peak(later, 1) > 0.2f);
        if (!hearThem) Assert.Equal(0, Peak(later, 0));
        if (!hearMe) Assert.Equal(0, Peak(later, 1));
    }

    [Fact]
    public void AMonoRecordingPlaysOnBothSides()
    {
        using var file = new TemporaryFile("mono-play.ogg");
        TestRecording.Write(file.Path, 2, channels: 1);
        using var source = new PlaybackSource(file.Path);
        var chunk = new float[2 * SampleRate];
        Assert.Equal(SampleRate, source.Read(chunk));
        Assert.True(Peak(chunk, 0) > TestRecording.ThemLevel * 0.8f);
        for (var frame = 0; frame < SampleRate; frame++) Assert.Equal(chunk[frame * 2], chunk[frame * 2 + 1]);
    }

    [Fact]
    public void NothingIsReadAfterDisposing()
    {
        var source = new PlaybackSource(recording.Path);
        source.Dispose();
        source.Seek(3);
        Assert.Equal(0, source.Read(new float[960]));
        source.Dispose();
    }

    [Fact]
    public void ThroughAnOutputTheHeardPositionFollowsPlayPauseAndSeek()
    {
        using var source = new PlaybackSource(recording.Path) { Rate = 2 };
        var device = new FakeAudioDevice();
        using var output = new AudioOutput(source.Read, device);
        Assert.Equal(0, source.PositionHeard(output.QueuedFrames));

        output.Play();
        Wait(() => device.IsStarted);
        Assert.Equal(AudioOutput.MostQueuedFrames * 2.0 / SampleRate, source.Position, 2);
        Assert.InRange(source.PositionHeard(output.QueuedFrames), 0, 0.1);

        device.Hear(4_800);
        Wait(() => device.FramesWritten == AudioOutput.MostQueuedFrames + 4_800);
        output.Pause();
        Wait(() => !device.IsStarted && output.QueuedFrames == AudioOutput.MostQueuedFrames);
        Assert.Equal(0.2, source.PositionHeard(output.QueuedFrames), 2);

        output.Flush(() => source.Seek(TestRecording.BurstAt));
        Assert.Equal(TestRecording.BurstAt, source.PositionHeard(output.QueuedFrames), 6);
        output.Play();
        Wait(() => device.Resets == 1 && device.IsStarted);
        Assert.InRange(source.PositionHeard(output.QueuedFrames), TestRecording.BurstAt, TestRecording.BurstAt + 0.1);
        Assert.Contains(device.WrittenSinceReset.Take(2_400), sample => Math.Abs(sample) > 0.3f);
    }

    private static void Wait(Func<bool> condition)
    {
        var deadline = Environment.TickCount64 + 10_000;
        while (!condition())
        {
            Assert.True(Environment.TickCount64 < deadline, "timed out");
            Thread.Sleep(1);
        }
    }

    private static void WriteBothTalking(string path)
    {
        using var encoder = new OggOpusEncoder(path, 2, RecordingFile.OpusBitrate);
        var them = Tones.Tone(220, 0.4, 2);
        var me = Tones.Tone(330, 0.4, 2);
        var interleaved = new float[them.Length * 2];
        for (var frame = 0; frame < them.Length; frame++)
        {
            interleaved[frame * 2] = them[frame];
            interleaved[frame * 2 + 1] = me[frame];
        }
        encoder.Append(interleaved);
        encoder.Finish();
    }

    private static double Crossings(ReadOnlySpan<float> stereo, int channel)
    {
        var crossings = 0;
        for (var frame = 1; frame < stereo.Length / 2; frame++)
        {
            if (stereo[(frame - 1) * 2 + channel] < 0 && stereo[frame * 2 + channel] >= 0) crossings++;
        }
        return crossings * (double)SampleRate / (stereo.Length / 2);
    }

    private static float Peak(ReadOnlySpan<float> stereo, int channel)
    {
        var peak = 0f;
        for (var index = channel; index < stereo.Length; index += 2) peak = Math.Max(peak, Math.Abs(stereo[index]));
        return peak;
    }
}
