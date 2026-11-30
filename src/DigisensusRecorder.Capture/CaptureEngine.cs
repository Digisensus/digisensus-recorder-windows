using DigisensusRecorder.Audio;

namespace DigisensusRecorder.Capture;

public sealed record SpeechStats(double Them, double Me);

public sealed class CaptureEngine : IDisposable
{
    private static readonly TimeSpan LevelReportInterval = TimeSpan.FromMilliseconds(60);

    private readonly object writerLock = new();
    private readonly object controlLock = new();
    private StereoWriter? writer;
    private WasapiCapture? app;
    private WasapiCapture? microphone;
    private float appPeak;
    private float micPeak;
    private TimeSpan lastLevelReport = AudioTime.Now;

    public Action<float, float>? OnLevels { get; set; }

    public Action<Exception>? OnFailure { get; set; }

    public IReadOnlyList<CaptureStatistics> Statistics
    {
        get
        {
            lock (controlLock)
            {
                return new[] { app, microphone }.OfType<WasapiCapture>().Select(capture => capture.Statistics).ToList();
            }
        }
    }

    public bool RecordsWholeSystem { get; private set; }

    public void Start(AudioSource source, string? microphoneId, string path, bool autoBalance, bool removeCrosstalk,
        bool wholeSystem = false)
    {
        var processor = autoBalance || removeCrosstalk ? new StereoProcessor(autoBalance, removeCrosstalk) : null;
        Start(() => Open(source), wholeSystem, microphoneId, path, processor);
    }

    public void StartTest(string? microphoneId, string path, bool wholeSystem = false)
    {
        var own = (uint)Environment.ProcessId;
        Start(() => ProcessLoopback.Open(own, includeProcessTree: true, "this app"), wholeSystem, microphoneId, path, null);
    }

    public SpeechStats? Stop()
    {
        lock (controlLock)
        {
            StopSources();
            lock (writerLock)
            {
                if (writer is null) return null;
                var seconds = writer.SpeechSeconds;
                try
                {
                    writer.Finish();
                }
                finally
                {
                    writer.Dispose();
                    writer = null;
                }
                return seconds is { } spoken ? new SpeechStats(spoken.Left, spoken.Right) : null;
            }
        }
    }

    public void Dispose() => Stop();

    private static WasapiCapture Open(AudioSource source) => source switch
    {
        AudioSource.Application application => ProcessLoopback.Open(
            application.ProcessId, includeProcessTree: true, application.ExecutableName),
        AudioSource.SystemAudio => ProcessLoopback.Open(
            (uint)Environment.ProcessId, includeProcessTree: false, "system audio"),
        _ => throw new ArgumentOutOfRangeException(nameof(source)),
    };

    private void Start(Func<WasapiCapture> openApp, bool wholeSystem, string? microphoneId, string path,
        StereoProcessor? processor)
    {
        lock (controlLock)
        {
            if (writer is not null) throw new InvalidOperationException("A recording is already running.");
            var newWriter = new StereoWriter(path, processor) { OnLevels = ReportLevels };
            lock (writerLock) writer = newWriter;
            try
            {
                microphone = Microphones.Open(microphoneId);
                app = OpenAppOrWholeSystem(openApp, wholeSystem);
                microphone.Start((mono, time) => Write(mono, time, StereoChannel.Right), Fail);
                app.Start((mono, time) => Write(mono, time, StereoChannel.Left), Fail);
            }
            catch
            {
                StopSources();
                lock (writerLock)
                {
                    writer?.Dispose();
                    writer = null;
                }
                File.Delete(path);
                throw;
            }
        }
    }

    private WasapiCapture OpenAppOrWholeSystem(Func<WasapiCapture> openApp, bool wholeSystem)
    {
        RecordsWholeSystem = wholeSystem || !PerAppCapture.IsOffered;
        if (!RecordsWholeSystem)
        {
            try
            {
                return openApp();
            }
            catch (Exception error) when (AudioFailure.Is(error))
            {
                RecordsWholeSystem = true;
            }
        }
        return EndpointLoopback.Open();
    }

    private void StopSources()
    {
        app?.Dispose();
        app = null;
        microphone?.Dispose();
        microphone = null;
    }

    private void Write(ReadOnlySpan<float> mono, TimeSpan time, StereoChannel channel)
    {
        lock (writerLock)
        {
            if (writer is null) return;
            try
            {
                writer.Append(mono, time, channel);
            }
            catch (IOException error)
            {
                writer.Dispose();
                writer = null;
                Fail(error);
            }
        }
    }

    private void Fail(Exception error) => ThreadPool.QueueUserWorkItem(_ => OnFailure?.Invoke(error));

    private void ReportLevels(float appLevel, float micLevel)
    {
        appPeak = MathF.Max(appPeak, appLevel);
        micPeak = MathF.Max(micPeak, micLevel);
        var now = AudioTime.Now;
        if (now - lastLevelReport <= LevelReportInterval) return;
        lastLevelReport = now;
        var levels = (appPeak, micPeak);
        appPeak = 0;
        micPeak = 0;
        OnLevels?.Invoke(levels.appPeak, levels.micPeak);
    }
}
