namespace DigisensusRecorder.Core.Tests;

public class UsageStatisticsTests
{
    private readonly AppVersion appVersion = new(new FakeAppInfo(), new FakeHardware());

    private HttpRequestMessage Tagged(bool launch, Action<InMemorySettingsStore> configure, FakeMachine? machine = null)
    {
        var defaults = new InMemorySettingsStore();
        configure(defaults);
        var language = new AppLanguageSettings(defaults, new FakeSystemLanguages("lt-LT", "en-US"));
        var request = new HttpRequestMessage(HttpMethod.Get, "https://recorder.example/v1/messages");
        new UsageStatistics(defaults, appVersion, machine ?? new FakeMachine(), language).Tag(request, launch);
        return request;
    }

    private static string? Header(HttpRequestMessage request, string name) =>
        request.Headers.TryGetValues(name, out var values) ? string.Join(", ", values) : null;

    [Fact]
    public void SharedByDefault()
    {
        var request = Tagged(launch: true, _ => { });
        Assert.Equal(appVersion.Build, Header(request, "X-App-Build"));
        Assert.Equal(appVersion.Distribution, Header(request, "X-App-Distribution"));
        Assert.Equal(appVersion.DeviceID, Header(request, "X-Device-ID"));
        Assert.Equal("1", Header(request, "X-App-Launch"));
        Assert.StartsWith("Apple M", Header(request, "X-App-Chip"));
        Assert.Contains(",", Header(request, "X-App-Model"));
        Assert.Equal("lt", Header(request, "X-App-UI-Language"));
        Assert.Equal("lt", Header(request, "X-App-Language"));
        Assert.Equal("digisensus", Header(request, "X-AI-Service"));
        Assert.Null(Header(request, "X-AI-Transcription"));
        Assert.Null(Header(request, "X-App-OS"));
    }

    [Fact]
    public void OwnServiceNamesOnlyKnownPresets()
    {
        var request = Tagged(launch: false, defaults =>
        {
            defaults.Set("aiService", "own");
            defaults.Set("transcriptionPreset", "local");
            defaults.Set("summaryPreset", "https://example.com/v1");
        });
        Assert.Null(Header(request, "X-App-Launch"));
        Assert.Equal("own", Header(request, "X-AI-Service"));
        Assert.Equal("local", Header(request, "X-AI-Transcription"));
        Assert.Null(Header(request, "X-AI-Summary"));
    }

    [Fact]
    public void TurnedOffSendsOnlyTheVersion()
    {
        var request = Tagged(launch: true, defaults =>
        {
            defaults.Set(UsageStatistics.SharingKey, false);
            defaults.Set("aiService", "own");
        });
        Assert.Equal(appVersion.Build, Header(request, "X-App-Build"));
        Assert.NotNull(Header(request, "X-App-Distribution"));
        foreach (var header in new[] { "X-Device-ID", "X-App-Launch", "X-App-Model", "X-App-Chip", "X-App-Language", "X-App-UI-Language", "X-AI-Service", "X-App-OS" })
        {
            Assert.Null(Header(request, header));
        }
    }

    [Fact]
    public void AWindowsMachineDescribesItselfInTheSameHeaders()
    {
        var machine = new FakeMachine("OFFICE-PC", "Dell XPS 15 9530", "13th Gen Intel(R) Core(TM) i7-13700H", "Windows 11 26100");
        var request = Tagged(launch: false, _ => { }, machine);
        Assert.Equal("Dell XPS 15 9530", Header(request, "X-App-Model"));
        Assert.Equal("13th Gen Intel(R) Core(TM) i7-13700H", Header(request, "X-App-Chip"));
        Assert.Equal("Windows 11 26100", Header(request, "X-App-OS"));
    }

    [Fact]
    public void TheDeviceIdentifierIsSixtyFourLowercaseHexOfTheHardwareId()
    {
        var id = Assert.IsType<string>(appVersion.DeviceID);
        Assert.Matches("^[0-9a-f]{64}$", id);
        Assert.Equal(AppVersion.DeviceIdentifier("0F1E2D3C-4B5A-6978-8796-A5B4C3D2E1F0"), id);
        Assert.Equal("ba5456b2755db98817680ceb9462e2aebaae05461cd23cb9b6f4b47680edb5d4", id);
        Assert.Null(new AppVersion(new FakeAppInfo(), new FakeHardware(null)).DeviceID);
    }
}
