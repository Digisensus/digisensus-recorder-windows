namespace DigisensusRecorder.Audio.Tests;

public class RecordingFileTests
{
    [Fact]
    public void NamesFollowTheRecording()
    {
        var recording = Path.Combine("calls", "2026-11-29 10.15.00 Zoom.ogg");
        var capture = RecordingFile.CapturePath(recording);
        Assert.Equal(Path.Combine("calls", "2026-11-29 10.15.00 Zoom.capture.wav"), capture);
        Assert.True(RecordingFile.IsCapture(capture));
        Assert.False(RecordingFile.IsCapture(recording));
        Assert.Equal(recording, RecordingFile.RecordingPath(capture));
        Assert.Equal(recording + ".part", RecordingFile.PartialPath(recording));
        Assert.Equal(Path.Combine("calls", "2026-11-29 10.15.00 Zoom.notes.txt"), RecordingFile.NotesPath(recording));
    }

    [Fact]
    public void EncodesACaptureToOggOpus()
    {
        using var capture = new TemporaryFile("call.capture.wav");
        using var recording = new TemporaryFile("call.ogg");
        var writer = new StereoWriter(capture.Path, null);
        var tone = new float[48_000];
        for (var frame = 0; frame < tone.Length; frame++) tone[frame] = 0.4f * MathF.Sin(frame * 2 * MathF.PI * 500 / 48_000);
        for (var second = 0; second < 3; second++)
        {
            writer.Append(tone, TimeSpan.FromSeconds(second), StereoChannel.Left);
            writer.Append(new float[48_000], TimeSpan.FromSeconds(second), StereoChannel.Right);
        }
        writer.Finish();

        Assert.True(RecordingFile.TryEncodeOpus(capture.Path, recording.Path, 64_000, null, out var failure), failure);
        Assert.Null(failure);
        Assert.False(File.Exists(RecordingFile.PartialPath(recording.Path)));
        Assert.Equal(3.0, OggOpusDecoder.Duration(recording.Path)!.Value, 3);

        Assert.True(RecordingFile.TryEncodeOpus(capture.Path, recording.Path, 64_000, 1.25, out _));
        Assert.Equal(1.25, OggOpusDecoder.Duration(recording.Path)!.Value, 3);
    }

    [Fact]
    public void ACaptureCutShortByACrashIsStillReadable()
    {
        using var capture = new TemporaryFile("crashed.capture.wav");
        using var recording = new TemporaryFile("crashed.ogg");
        var writer = new StereoWriter(capture.Path, null);
        var tone = new float[48_000];
        Array.Fill(tone, 0.25f);
        for (var second = 0; second < 6; second++)
        {
            writer.Append(tone, TimeSpan.FromSeconds(second), StereoChannel.Left);
            writer.Append(tone, TimeSpan.FromSeconds(second), StereoChannel.Right);
        }
        File.Copy(capture.Path, capture.Path + ".part", overwrite: true);
        writer.Finish();

        Assert.True(RecordingFile.TryEncodeOpus(capture.Path + ".part", recording.Path, 64_000, null, out var failure), failure);
        Assert.InRange(OggOpusDecoder.Duration(recording.Path)!.Value, 5.0, 6.0);
    }

    [Fact]
    public void ReportsWhyACaptureCouldNotBeEncoded()
    {
        using var capture = new TemporaryFile("empty.capture.wav");
        using var recording = new TemporaryFile("empty.ogg");
        new WavWriter(capture.Path, 48_000, 2).Finish();
        Assert.False(RecordingFile.TryEncodeOpus(capture.Path, recording.Path, 64_000, null, out var failure));
        Assert.Contains("no audio", failure);
        Assert.False(File.Exists(recording.Path));
    }
}
