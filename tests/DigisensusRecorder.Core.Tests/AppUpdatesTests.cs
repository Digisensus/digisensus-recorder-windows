using System.Security.Cryptography;
using System.Text;
using DigisensusRecorder.Core;
using Xunit;

namespace DigisensusRecorder.Core.Tests;

public class AppUpdatesTests : IDisposable
{
    private const string Key = "zHJZY3csWKYtWP/6EDVPLvyrSxmvynYgn/kGjWEwetI=";
    private const string Signature = "pEm+uY2VVjNKjsNiNgs45dJ7MHw8dpIky5bkX/Sz71Z+Ns9VaF2QlHIt3cBrO75cdeXFJ/nfeI28YBrPTd2qDw==";
    private const string Installer = "Digisensus Recorder update test vector\n";

    private sealed record App(string Version, string Build, string Distribution) : IAppInfo;

    private sealed class Hardware : IHardwareIdentity
    {
        public string? HardwareId => "test";
    }

    private readonly StubHandler handler = new();
    private readonly string folder = Path.Combine(Path.GetTempPath(), $"updates-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }

    private AppUpdates Updates(string build = "2", string key = Key, string system = "10.0.26100") =>
        new(new AppHttp(handler), new AppVersion(new App("1.0.0", build, "windows-direct"), new Hardware()), key, new Uri("https://example.test"),
            system: Version.Parse(system));

    private static string Feed(long build = 3, string? sha256 = null, string signature = Signature, long? length = null,
        string version = "1.1.0", string system = "10.0.19041") => $$"""
        {"version":"{{version}}","build":{{build}},"platform":"windows","arch":"x64","min_os":"{{system}}",
         "notes_url":"https://example.test/v1/app/windows/releases/{{build}}/notes",
         "download_url":"https://example.test/v1/app/windows/releases/{{build}}/download?arch=x64",
         "length":{{length ?? Encoding.ASCII.GetByteCount(Installer)}},
         "sha256":"{{sha256 ?? Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(Installer)))}}",
         "ed_signature":"{{signature}}","critical":false,"min_build_windows_direct":0,"min_build_windows_store":0}
        """;

    [Fact]
    public async Task AsksTheFeedForItsPlatformChannelAndArchitecture()
    {
        handler.Enqueue(200, Feed());
        var release = await Updates().LatestAsync(includesBetas: true, "arm64");
        var sent = Assert.Single(handler.Requests);
        Assert.Equal("/v1/app/latest", sent.Url.AbsolutePath);
        Assert.Equal("?platform=windows&channel=beta&arch=arm64", sent.Url.Query);
        Assert.Equal("2", sent.Header("X-App-Build"));
        Assert.Equal("windows-direct", sent.Header("X-App-Distribution"));
        Assert.Null(sent.Header("X-Device-ID"));
        Assert.NotNull(release);
        Assert.Equal("1.1.0", release.Version);
        Assert.Equal(3, release.Build);
    }

    private AppUpdates LinuxUpdates() =>
        new(new AppHttp(handler), new AppVersion(new App("1.0.0", "2", "linux-direct"), new Hardware()), Key, new Uri("https://example.test"),
            platform: AppUpdates.Linux);

    private static AppRelease LinuxRelease(string arch = "arm64") => AppRelease.Decoded(Encoding.UTF8.GetBytes(
        Feed().Replace("\"platform\":\"windows\",\"arch\":\"x64\",\"min_os\":\"10.0.19041\"", $"\"platform\":\"linux\",\"arch\":\"{arch}\",\"min_os\":\"\"",
            StringComparison.Ordinal)))!;

    [Fact]
    public async Task TheLinuxAppAsksForLinuxReleases()
    {
        handler.Enqueue(200, Feed());
        await LinuxUpdates().LatestAsync(includesBetas: false, "arm64");
        var sent = Assert.Single(handler.Requests);
        Assert.Equal("?platform=linux&channel=stable&arch=arm64", sent.Url.Query);
        Assert.Equal("linux-direct", sent.Header("X-App-Distribution"));
    }

    [Theory]
    [InlineData("arm64", "arm64", true)]
    [InlineData("x64", "x64", true)]
    [InlineData("x64", "arm64", false)]
    [InlineData("arm64", "x64", false)]
    [InlineData("riscv64", "riscv64", false)]
    [InlineData("../x64", "x64", false)]
    public void TheFeedSaysWhichProcessorAReleaseIsBuiltFor(string offered, string machine, bool expected)
    {
        Assert.Equal(expected, LinuxRelease(offered).IsBuiltFor(machine));
    }

    [Fact]
    public void AFeedThatNamesNoProcessorIsBuiltForNone()
    {
        var release = AppRelease.Decoded(Encoding.UTF8.GetBytes(Feed().Replace("\"arch\":\"x64\",", "", StringComparison.Ordinal)))!;
        Assert.Null(release.Architecture);
        Assert.False(release.IsBuiltFor("x64"));
    }

    [Fact]
    public void ALinuxReleaseNamesNoOldestSystem()
    {
        var release = LinuxRelease();
        Assert.Null(release.MinimumSystem);
        Assert.True(LinuxUpdates().Runs(release));
    }

    [Fact]
    public async Task ALinuxDownloadIsKeptAsAnAppImage()
    {
        handler.Enqueue(200, Installer);
        var path = await LinuxUpdates().DownloadAsync(LinuxRelease(), folder);
        Assert.Equal(Installer, File.ReadAllText(path));
        Assert.Equal("Digisensus-Recorder-1.1.0-3.AppImage", Path.GetFileName(path));
    }

    [Fact]
    public async Task NoReleaseIsNotAnError()
    {
        handler.Enqueue(404, """{"error":{"code":"no_release"}}""");
        Assert.Null(await Updates().LatestAsync(includesBetas: false, "x64"));
    }

    [Fact]
    public async Task AnUnreadableFeedIsRefused()
    {
        handler.Enqueue(200, """{"version":"1.1.0"}""");
        await Assert.ThrowsAsync<UpdateRefused>(() => Updates().LatestAsync(includesBetas: false, "x64"));
    }

    [Theory]
    [InlineData("2", 3, true)]
    [InlineData("3", 3, false)]
    [InlineData("4", 3, false)]
    public void OnlyAHigherBuildIsNewer(string current, long offered, bool expected)
    {
        var release = AppRelease.Decoded(Encoding.UTF8.GetBytes(Feed(offered)))!;
        Assert.Equal(expected, Updates(current).IsNewer(release));
    }

    [Theory]
    [InlineData("1.1.0", true)]
    [InlineData("12.0", true)]
    [InlineData("", false)]
    [InlineData("1..0", false)]
    [InlineData(".1", false)]
    [InlineData("1.1.0-beta", false)]
    [InlineData("..\\\\..\\\\Startup\\\\1.0", false)]
    [InlineData("../1.0", false)]
    public void AVersionIsOnlyNumbersAndDots(string version, bool accepted)
    {
        Assert.Equal(accepted, AppRelease.Decoded(Encoding.UTF8.GetBytes(Feed(version: version))) is not null);
    }

    [Theory]
    [InlineData("10.0.19041", "10.0.19045", true)]
    [InlineData("10.0.22000", "10.0.19045", false)]
    [InlineData("10.0.22000", "10.0.22000", true)]
    [InlineData("not a version", "10.0.19045", true)]
    public void AReleaseForANewerWindowsIsNotOffered(string wanted, string system, bool expected)
    {
        var release = AppRelease.Decoded(Encoding.UTF8.GetBytes(Feed(system: wanted)))!;
        Assert.Equal(expected, Updates(system: system).Runs(release));
    }

    [Fact]
    public async Task DownloadsAndKeepsAnInstallerThatPassesEveryCheck()
    {
        var release = AppRelease.Decoded(Encoding.UTF8.GetBytes(Feed()))!;
        handler.Enqueue(200, Installer);
        var path = await Updates().DownloadAsync(release, folder);
        Assert.Equal(Installer, File.ReadAllText(path));
        Assert.Equal("Digisensus-Recorder-1.1.0-3-setup.exe", Path.GetFileName(path));

        var again = await Updates().DownloadAsync(release, folder);
        Assert.Equal(path, again);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task RefusesAnInstallerWithAnotherSignature()
    {
        var forged = Convert.ToBase64String(new byte[64]);
        var release = AppRelease.Decoded(Encoding.UTF8.GetBytes(Feed(signature: forged)))!;
        handler.Enqueue(200, Installer);
        await Assert.ThrowsAsync<UpdateRefused>(() => Updates().DownloadAsync(release, folder));
        Assert.Empty(Directory.GetFiles(folder));
    }

    [Fact]
    public async Task RefusesAChangedInstaller()
    {
        var release = AppRelease.Decoded(Encoding.UTF8.GetBytes(Feed()))!;
        handler.Enqueue(200, Installer.Replace("update", "UPDATE", StringComparison.Ordinal));
        await Assert.ThrowsAsync<UpdateRefused>(() => Updates().DownloadAsync(release, folder));
        Assert.Empty(Directory.GetFiles(folder));
    }

    [Fact]
    public async Task RefusesWhenTheDigestInTheFeedMatchesAChangedFile()
    {
        var changed = Installer + "extra";
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(changed)));
        var release = AppRelease.Decoded(Encoding.UTF8.GetBytes(Feed(sha256: digest, length: changed.Length)))!;
        handler.Enqueue(200, changed);
        await Assert.ThrowsAsync<UpdateRefused>(() => Updates().DownloadAsync(release, folder));
    }

    [Fact]
    public async Task ABuildWithoutAKeyNeverInstallsAnything()
    {
        var release = AppRelease.Decoded(Encoding.UTF8.GetBytes(Feed()))!;
        await Assert.ThrowsAsync<UpdateRefused>(() => Updates(key: "").DownloadAsync(release, folder));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task AFailedDownloadLeavesNothingBehind()
    {
        var release = AppRelease.Decoded(Encoding.UTF8.GetBytes(Feed()))!;
        handler.Enqueue(503, "");
        await Assert.ThrowsAsync<UpdateRefused>(() => Updates().DownloadAsync(release, folder));
        Assert.Empty(Directory.GetFiles(folder));
    }
}
