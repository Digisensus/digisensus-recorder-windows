namespace DigisensusRecorder.Core.Tests;

internal sealed record FakeAppInfo(string Version = "1.5.0", string Build = "115", string Distribution = AppDistribution.Direct) : IAppInfo;

internal sealed record FakeHardware(string? HardwareId = "0F1E2D3C-4B5A-6978-8796-A5B4C3D2E1F0") : IHardwareIdentity;

internal sealed record FakeMachine(
    string DeviceName = "Test PC",
    string? MachineModel = "Mac16,5",
    string? ProcessorName = "Apple M4 Max",
    string? OperatingSystem = null) : IMachineDescription;

internal sealed record FakeSystemLanguages(params string[] Languages) : ISystemLanguages
{
    public IReadOnlyList<string> PreferredLanguages => Languages;
}

internal sealed class FakeAudio : IRecordingAudio
{
    private readonly Lock gate = new();
    private readonly List<string> extracted = [];

    public double? FileDuration { get; init; } = 42;

    public IReadOnlyList<string> Extracted
    {
        get
        {
            lock (gate) return [.. extracted];
        }
    }

    public double? Duration(string file) => FileDuration;

    public string ExtractChannel(int index, string file, int bitrate)
    {
        if (!File.Exists(file)) throw new FileNotFoundException("no such recording", file);
        var mono = Path.Combine(Path.GetTempPath(), $"digisensus-recorder-channel{index}-{Guid.NewGuid()}.ogg");
        File.WriteAllText(mono, $"channel {index}");
        lock (gate) extracted.Add(mono);
        return mono;
    }

    public List<(string Path, int Bitrate)> Copies { get; } = [];

    public Action? DuringCopy { get; init; }

    public double CopyOvershoot { get; init; } = 1;

    public string Copy(string file, int bitrate, CancellationToken cancellation)
    {
        DuringCopy?.Invoke();
        cancellation.ThrowIfCancellationRequested();
        var copy = Path.Combine(Path.GetTempPath(), $"digisensus-recorder-upload-{Guid.NewGuid()}.ogg");
        File.WriteAllBytes(copy, new byte[(int)(bitrate / 8.0 * FileDuration!.Value * CopyOvershoot)]);
        Copies.Add((copy, bitrate));
        return copy;
    }
}

internal sealed class RememberingTrash : IFileTrash
{
    public List<string> Trashed { get; } = [];

    public void Trash(string path)
    {
        Trashed.Add(path);
        File.Delete(path);
    }
}

internal sealed class RememberingOpener : ILinkOpener
{
    public List<string> Links { get; } = [];

    public List<string> Files { get; } = [];

    public void Open(string link) => Links.Add(link);

    public void OpenFile(string path) => Files.Add(path);
}

internal sealed class RememberingLog : IAppLog
{
    private readonly Lock gate = new();
    private readonly List<string> lines = [];

    public IReadOnlyList<string> Lines
    {
        get
        {
            lock (gate) return [.. lines];
        }
    }

    public void Write(string message)
    {
        lock (gate) lines.Add(message);
    }
}

internal sealed class ImpatientTime(DateTimeOffset? now = null) : TimeProvider
{
    private readonly Lock gate = new();
    private readonly List<TimeSpan> waits = [];
    private DateTimeOffset current = now ?? DateTimeOffset.UtcNow;

    public IReadOnlyList<TimeSpan> Waits
    {
        get
        {
            lock (gate) return [.. waits];
        }
    }

    public override DateTimeOffset GetUtcNow()
    {
        lock (gate) return current;
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        lock (gate)
        {
            waits.Add(dueTime);
            current += dueTime;
        }
        return System.CreateTimer(callback, state, TimeSpan.Zero, Timeout.InfiniteTimeSpan);
    }
}

internal sealed class World : IDisposable
{
    public StubHandler Network { get; } = new();
    public InMemorySettingsStore Settings { get; } = new();
    public InMemorySecretStore Secrets { get; } = new();
    public FakeAudio Audio { get; } = new();
    public RememberingLog Log { get; } = new();
    public ImpatientTime Time { get; } = new();
    public AppHttp Http { get; }
    public AppVersion AppVersion { get; } = new(new FakeAppInfo(), new FakeHardware());
    public AppLanguageSettings Language { get; }

    public World(params string[] systemLanguages)
    {
        Http = new AppHttp(Network);
        Language = new AppLanguageSettings(Settings, new FakeSystemLanguages(systemLanguages.Length == 0 ? ["en-US"] : systemLanguages));
    }

    public TranscriptionClient TranscriptionClient(TranscriptionSettings settings) => new(settings, Http, AppVersion, Audio, Log, Time);

    public SummaryClient SummaryClient(SummarySettings settings) => new(settings, Http, AppVersion);

    public DigisensusAccount Account(Uri? server = null, ISecretStore? secrets = null) =>
        new(Http, AppVersion, secrets ?? Secrets, Settings, new FakeMachine(), server ?? new Uri("https://recorder.example"), Log, Time);

    public void Dispose() => Http.Dispose();
}

internal static class LinkReading
{
    public static string? Query(string link, string name)
    {
        var query = link[(link.IndexOf('?') + 1)..];
        foreach (var item in query.Split('&'))
        {
            var parts = item.Split('=', 2);
            if (Links.Decoded(parts[0]) == name) return Links.Decoded(parts.Length > 1 ? parts[1] : "");
        }
        return null;
    }
}
