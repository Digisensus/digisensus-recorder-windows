namespace DigisensusRecorder.Audio.Tests;

public class AudioOutputTests
{
    private const int Full = AudioOutput.MostQueuedFrames;
    private readonly FakeAudioDevice device = new();
    private readonly Counting source = new();

    [Fact]
    public void PlayingFillsTheDeviceAndStartsIt()
    {
        using var output = new AudioOutput(source.Read, device);
        Assert.False(output.IsPlaying);
        Assert.Equal(0, device.OpenAttempts);

        output.Play();
        Wait(() => device.IsStarted);

        Assert.True(output.IsPlaying);
        Assert.Equal(Full, device.Queued);
        AssertCountsFrom(0, device.WrittenSinceReset);
        Assert.InRange(output.QueuedFrames, 1, Full);
        Assert.Equal(1, device.ThreadStarts);
    }

    [Fact]
    public void KeepsTheDeviceFedWithoutGapsOrRepeats()
    {
        using var output = new AudioOutput(source.Read, device);
        output.Play();
        Wait(() => device.IsStarted);

        for (var round = 1; round <= 30; round++)
        {
            device.Hear(1_000);
            var expected = Full + round * 1_000;
            Wait(() => device.FramesWritten == expected);
        }
        AssertCountsFrom(0, device.WrittenSinceReset);
        Assert.Equal(Full, device.Queued);
        Assert.Equal(1, device.Threads);
    }

    [Fact]
    public void PausingStopsTheDeviceAndKeepsWhatIsQueued()
    {
        using var output = new AudioOutput(source.Read, device);
        output.Play();
        Wait(() => device.IsStarted);
        device.Hear(3_000);
        Wait(() => device.Queued == Full);

        output.Pause();
        Assert.False(output.IsPlaying);
        Wait(() => !device.IsStarted);
        Wait(() => output.QueuedFrames == Full);
        Thread.Sleep(60);
        Assert.Equal(Full + 3_000, device.FramesWritten);
        Assert.Equal(Full, output.QueuedFrames);
        Assert.Equal(0, device.Resets);

        output.Play();
        Wait(() => device.IsStarted && device.Queued == Full);
        AssertCountsFrom(0, device.WrittenSinceReset);
        Assert.Equal(1, device.Opens);
    }

    [Fact]
    public void FlushingDropsQueuedSoundAndContinuesFromTheNewPlace()
    {
        using var output = new AudioOutput(source.Read, device);
        output.Play();
        Wait(() => device.IsStarted);

        var random = new Random(5);
        for (var round = 1; round <= 100; round++)
        {
            var target = random.Next(1, 100_000) * 100;
            output.Flush(() => source.Next = target);
            Assert.Equal(0, output.QueuedFrames);
            Wait(() => device.Resets == round && device.IsStarted);
            AssertCountsFrom(target, device.WrittenSinceReset);
            device.Hear(random.Next(0, 2_000));
        }
        Assert.Equal(1, device.Opens);
        Assert.Equal(1, device.Threads);
    }

    [Fact]
    public void FlushingWhilePausedWaitsForPlay()
    {
        using var output = new AudioOutput(source.Read, device);
        output.Play();
        Wait(() => device.IsStarted);
        output.Pause();
        Wait(() => !device.IsStarted);

        output.Flush(() => source.Next = 500);
        Wait(() => device.Resets == 1);
        Thread.Sleep(40);
        Assert.False(device.IsStarted);
        Assert.Equal(0, device.Queued);
        Assert.Equal(0, output.QueuedFrames);

        output.Play();
        Wait(() => device.IsStarted);
        AssertCountsFrom(500, device.WrittenSinceReset);
    }

    [Fact]
    public void EndsOnceTheSourceRanOutAndEverythingWasHeard()
    {
        var ended = 0;
        source.Limit = Full + 2_400;
        using var output = new AudioOutput(source.Read, device) { OnEnded = () => Interlocked.Increment(ref ended) };
        output.Play();
        Wait(() => device.IsStarted);

        device.Hear(Full);
        Wait(() => device.Queued == 2_400);
        Thread.Sleep(40);
        Assert.Equal(0, ended);
        Assert.True(output.IsPlaying);

        device.Hear(2_400);
        Wait(() => ended == 1);
        Assert.False(output.IsPlaying);
        Assert.False(device.IsStarted);
        Assert.Equal(0, output.QueuedFrames);

        output.Flush(() => source.Next = Full);
        output.Play();
        Wait(() => device.IsStarted && device.Queued == 2_400);
        AssertCountsFrom(Full, device.WrittenSinceReset);
        device.Hear(2_400);
        Wait(() => ended == 2);
    }

    [Fact]
    public void ReopensTheDeviceWhenItBreaks()
    {
        Exception? failure = null;
        using var output = new AudioOutput(source.Read, device) { RetryInterval = TimeSpan.FromMilliseconds(5), OnFailure = error => failure = error };
        output.Play();
        Wait(() => device.IsStarted);

        device.BreakOnce();
        Wait(() => device.Opens == 2 && device.IsStarted);
        Assert.True(output.IsPlaying);
        Assert.Null(failure);
        AssertCountsFrom(Full, device.WrittenSinceReset);
        Assert.Equal(1, device.Threads);
    }

    [Fact]
    public void MovesToANewDefaultDevice()
    {
        using var output = new AudioOutput(source.Read, device) { DeviceCheckInterval = TimeSpan.FromMilliseconds(5) };
        output.Play();
        Wait(() => device.IsStarted);

        device.ChangeDefault();
        Wait(() => device.Opens == 2 && device.IsStarted);
        Assert.Equal(1, device.Closes);
        Assert.True(output.IsPlaying);
    }

    [Fact]
    public void GivesUpWhenThereIsNoDeviceAndCanTryAgainLater()
    {
        var failures = 0;
        device.FailsToOpen = true;
        using var output = new AudioOutput(source.Read, device)
        {
            RetryInterval = TimeSpan.FromMilliseconds(5),
            GiveUpAfter = TimeSpan.FromMilliseconds(60),
            OnFailure = _ => Interlocked.Increment(ref failures),
        };
        output.Play();
        Wait(() => failures == 1);
        Assert.False(output.IsPlaying);
        Assert.InRange(device.OpenAttempts, 2, 100);
        Assert.Equal(0, source.Next);

        device.FailsToOpen = false;
        output.Play();
        Wait(() => device.IsStarted);
        AssertCountsFrom(0, device.WrittenSinceReset);
        Assert.Equal(1, failures);
    }

    [Fact]
    public void StopsWhenTheRecordingCannotBeRead()
    {
        Exception? failure = null;
        source.FailAt = Full;
        using var output = new AudioOutput(source.Read, device) { OnFailure = error => failure = error };
        output.Play();
        Wait(() => device.IsStarted);
        device.Hear(100);
        Wait(() => failure is not null);
        Assert.IsType<IOException>(failure);
        Assert.False(output.IsPlaying);
        Assert.False(device.IsOpen);
    }

    [Fact]
    public void DisposingClosesTheDeviceOnItsOwnThread()
    {
        var output = new AudioOutput(source.Read, device);
        output.Play();
        Wait(() => device.IsStarted);

        output.Dispose();
        Assert.False(device.IsOpen);
        Assert.Equal(1, device.ThreadEnds);
        Assert.Equal(1, device.Threads);

        output.Play();
        output.Pause();
        output.Flush(() => source.Next = 7);
        output.Dispose();
        Assert.False(output.IsPlaying);
        Assert.Equal(1, device.Opens);

        new AudioOutput(source.Read, new FakeAudioDevice()).Dispose();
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

    private static void AssertCountsFrom(long first, float[] written)
    {
        Assert.NotEmpty(written);
        for (var index = 0; index < written.Length; index++) Assert.Equal(first + index, (long)written[index]);
    }

    private sealed class Counting
    {
        private long next;

        public long Next
        {
            get => Interlocked.Read(ref next);
            set => Interlocked.Exchange(ref next, value);
        }

        public long Limit { get; set; } = long.MaxValue;

        public long FailAt { get; set; } = long.MaxValue;

        public int Read(Span<float> stereo)
        {
            var frames = 0;
            while (frames < stereo.Length / 2 && next < Limit)
            {
                if (next >= FailAt) throw new IOException("the disk went away");
                stereo[frames * 2] = next;
                stereo[frames * 2 + 1] = next;
                next++;
                frames++;
            }
            return frames;
        }
    }
}
