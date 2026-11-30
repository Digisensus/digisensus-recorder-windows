namespace DigisensusRecorder.Audio.Tests;

[Collection(TestRecordingCollection.Name)]
public class WaveformTests(TestRecording recording)
{
    private const int Bins = 600;

    [Fact]
    public void ShowsWhoSpokeWhen()
    {
        var peaks = Waveform.Peaks(recording.Path, Bins);
        Assert.Equal(2, peaks.Length);
        Assert.Equal(Bins, peaks[0].Length);
        Assert.Equal(Bins, peaks[1].Length);

        for (var bin = 0; bin < Bins; bin++)
        {
            var start = bin * TestRecording.Seconds / Bins;
            var end = (bin + 1) * TestRecording.Seconds / Bins;
            if (end < TestRecording.ThemStopAt - 0.1)
            {
                Assert.InRange(peaks[0][bin], TestRecording.ThemLevel * 0.8f, TestRecording.ThemLevel * 1.2f);
                Assert.InRange(peaks[1][bin], 0, 0.02f);
            }
            if (start > TestRecording.MeStartAt + 0.1)
            {
                Assert.InRange(peaks[1][bin], TestRecording.MeLevel * 0.8f, TestRecording.MeLevel * 1.2f);
            }
            if (start > TestRecording.ThemStopAt + 0.1 && end < TestRecording.BurstAt - 0.1)
            {
                Assert.InRange(peaks[0][bin], 0, 0.02f);
            }
        }
        Assert.True(peaks[0][(int)(TestRecording.BurstAt * Bins / TestRecording.Seconds)] > 0.3f);
    }

    [Fact]
    public void MatchesMeasuringTheWholeFileInOneGo()
    {
        var peaks = Waveform.Peaks(recording.Path, Bins);
        var expected = new[] { new float[Bins], new float[Bins] };
        var decoded = recording.Decoded;
        var framesPerBin = recording.Frames / (double)Bins;
        for (var frame = 0; frame < recording.Frames; frame++)
        {
            var bin = Math.Min(Bins - 1, (int)(frame / framesPerBin));
            for (var lane = 0; lane < 2; lane++)
            {
                expected[lane][bin] = Math.Max(expected[lane][bin], Math.Abs(decoded[frame * 2 + lane]));
            }
        }
        for (var lane = 0; lane < 2; lane++)
        {
            for (var bin = 0; bin < Bins; bin++) Assert.Equal(expected[lane][bin], peaks[lane][bin], 0.02f);
        }
    }

    [Fact]
    public void AMonoRecordingFillsBothLanes()
    {
        using var file = new TemporaryFile("mono-wave.ogg");
        TestRecording.Write(file.Path, 2, channels: 1);
        var peaks = Waveform.Peaks(file.Path, 50);
        Assert.Equal(peaks[0], peaks[1]);
        Assert.All(peaks[0], peak => Assert.InRange(peak, TestRecording.ThemLevel * 0.8f, TestRecording.ThemLevel * 1.2f));
    }

    [Fact]
    public void ReportsProgressWithCopies()
    {
        var reports = new List<float[][]>();
        var peaks = Waveform.Peaks(recording.Path, Bins, CancellationToken.None, snapshot =>
        {
            lock (reports) reports.Add(snapshot);
        }, TimeSpan.Zero);

        Assert.NotEmpty(reports);
        Assert.All(reports, snapshot =>
        {
            Assert.Equal(Bins, snapshot[0].Length);
            Assert.Equal(Bins, snapshot[1].Length);
            Assert.NotSame(peaks[0], snapshot[0]);
        });
        Assert.Contains(reports, snapshot => snapshot[0].Count(peak => peak > 0) < Bins * 0.4);
    }

    [Fact]
    public void GivesNothingWhenCancelledOrUnreadable()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        AssertEmpty(Waveform.Peaks(recording.Path, Bins, cancelled.Token));

        using var missing = new TemporaryFile("missing.ogg");
        AssertEmpty(Waveform.Peaks(missing.Path, Bins));

        using var garbage = new TemporaryFile("garbage.ogg");
        File.WriteAllText(garbage.Path, "hello");
        AssertEmpty(Waveform.Peaks(garbage.Path, Bins));
    }

    [Fact]
    public void BarsTakeTheLoudestOfTheirShareOfThePeaks()
    {
        float[] peaks = [0.1f, 0.9f, 0.2f, 0.3f, 0.4f, 0.5f];
        Assert.Equal(0.9f, Waveform.BarPeak(peaks, 0, 3));
        Assert.Equal(0.3f, Waveform.BarPeak(peaks, 1, 3));
        Assert.Equal(0.5f, Waveform.BarPeak(peaks, 2, 3));
        Assert.Equal(0.1f, Waveform.BarPeak(peaks, 0, 12));
        Assert.Equal(0.1f, Waveform.BarPeak(peaks, 1, 12));
        Assert.Equal(0.5f, Waveform.BarPeak(peaks, 11, 12));
    }

    [Fact]
    public void BarsAreNeverInvisibleAndNeverTallerThanTheLane()
    {
        Assert.Equal(2, Waveform.BarHeight(0, 24));
        Assert.Equal(12, Waveform.BarHeight(0.25f, 24));
        Assert.Equal(24, Waveform.BarHeight(1, 24));
        Assert.Equal(24, Waveform.BarHeight(1.7f, 24));
        Assert.Equal(2, Waveform.BarHeight(float.NaN, 24));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-1, 0)]
    [InlineData(double.NaN, 0)]
    [InlineData(0.001, 1)]
    [InlineData(0.5, 25)]
    [InlineData(0.51, 26)]
    [InlineData(1, 50)]
    [InlineData(3, 50)]
    public void BarsBeforeThePlaybackPositionCountAsPlayed(double progress, int played)
    {
        Assert.Equal(played, Waveform.PlayedBars(50, progress));
    }

    private static void AssertEmpty(float[][] peaks)
    {
        Assert.Equal(2, peaks.Length);
        Assert.Empty(peaks[0]);
        Assert.Empty(peaks[1]);
    }
}
