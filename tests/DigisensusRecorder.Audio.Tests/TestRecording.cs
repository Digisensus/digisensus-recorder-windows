namespace DigisensusRecorder.Audio.Tests;

[CollectionDefinition(Name)]
public sealed class TestRecordingCollection : ICollectionFixture<TestRecording>
{
    public const string Name = "test recording";
}

public sealed class TestRecording : IDisposable
{
    public const int SampleRate = 48_000;
    public const double Seconds = 130;
    public const double ThemStopAt = 60;
    public const double MeStartAt = 60;
    public const double BurstAt = 100;
    public const double BurstSeconds = 0.2;
    public const float ThemLevel = 0.4f;
    public const float MeLevel = 0.2f;
    public const double ThemFrequency = 220;
    public const double MeFrequency = 330;

    private readonly TemporaryFile file = new("player-test.ogg");
    private readonly Lazy<float[]> decoded;

    public TestRecording()
    {
        Write(file.Path, Seconds);
        decoded = new Lazy<float[]>(() => Decode(Path));
    }

    public string Path => file.Path;

    public long Frames => (long)(Seconds * SampleRate);

    public float[] Decoded => decoded.Value;

    public void Dispose() => file.Dispose();

    public static void Write(string path, double seconds, int channels = 2)
    {
        using var encoder = new OggOpusEncoder(path, channels, channels == 2 ? RecordingFile.OpusBitrate : RecordingFile.MonoOpusBitrate);
        var total = (long)(seconds * SampleRate);
        var chunk = new float[SampleRate * channels];
        for (long start = 0; start < total; start += SampleRate)
        {
            var frames = (int)Math.Min(SampleRate, total - start);
            for (var frame = 0; frame < frames; frame++)
            {
                var time = (start + frame) / (double)SampleRate;
                chunk[frame * channels] = Them(time);
                if (channels > 1) chunk[frame * channels + 1] = Me(time);
            }
            encoder.Append(chunk.AsSpan(0, frames * channels));
        }
        encoder.Finish();
    }

    public static float[] Decode(string path)
    {
        var samples = new List<float>();
        OggOpusDecoder.Decode(path, (interleaved, _) => samples.AddRange(interleaved));
        return samples.ToArray();
    }

    private static float Them(double time)
    {
        if (time < ThemStopAt) return ThemLevel * (float)Math.Sin(2 * Math.PI * ThemFrequency * time);
        if (time >= BurstAt && time < BurstAt + BurstSeconds) return 0.5f * (float)Math.Sin(2 * Math.PI * 1000 * (time - BurstAt));
        return 0;
    }

    private static float Me(double time) =>
        time < MeStartAt ? 0 : MeLevel * (float)Math.Sin(2 * Math.PI * MeFrequency * time);
}
