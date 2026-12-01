using System.Globalization;
using System.Security.Cryptography;

namespace DigisensusRecorder.Core;

public sealed record AppRelease(
    string Version, long Build, Uri DownloadUrl, Uri? NotesUrl, long Length, string Sha256, string EdSignature, bool Critical,
    Version? MinimumSystem = null, string? Architecture = null)
{
    public const string X64 = "x64";
    public const string Arm64 = "arm64";

    public string FileName => string.Create(CultureInfo.InvariantCulture, $"Digisensus-Recorder-{Version}-{Build}-setup.exe");

    public static AppRelease? Decoded(byte[] body)
    {
        if (JsonRead.Object(body) is not { } json) return null;
        if (json.Str("version") is not { } version || !IsVersion(version) || json.Int("build") is not > 0) return null;
        if (json.Str("download_url") is not { } download || !IsWebAddress(download, out var downloadUrl)) return null;
        if (json.Int("length") is not > 0) return null;
        if (json.Str("sha256") is not { Length: 64 } sha256 || json.Str("ed_signature") is not { Length: > 0 } signature) return null;
        var notes = json.Str("notes_url") is { } address && IsWebAddress(address, out var notesUrl) ? notesUrl : null;
        var minimum = json.Str("min_os") is { } system && System.Version.TryParse(system, out var parsed) ? parsed : null;
        var architecture = json.Str("arch") is (X64 or Arm64) and var known ? known : null;
        return new AppRelease(version, json.Int("build") ?? 0, downloadUrl, notes, json.Int("length") ?? 0, sha256, signature,
            json.Flag("critical") ?? false, minimum, architecture);
    }

    public bool IsBuiltFor(string architecture) => Architecture == architecture;

    private static bool IsVersion(string text) =>
        text.Length is > 0 and <= 32 && char.IsAsciiDigit(text[0]) && char.IsAsciiDigit(text[^1])
        && text.All(letter => char.IsAsciiDigit(letter) || letter == '.') && !text.Contains("..", StringComparison.Ordinal);

    private static bool IsWebAddress(string text, out Uri url) =>
        Uri.TryCreate(text, UriKind.Absolute, out url!) && url.Scheme is "https" or "http";
}

public sealed class UpdateRefused(string reason) : Exception(reason);

public sealed class AppUpdates(
    AppHttp http, AppVersion appVersion, string publicKey, Uri? server = null, IAppLog? log = null, Version? system = null,
    string platform = AppUpdates.Windows)
{
    public const string Windows = "windows";
    public const string Linux = "linux";

    private readonly Uri server = server ?? DigisensusAccount.DefaultServer;
    private readonly IAppLog log = log ?? NoLog.Instance;

    public bool CanVerify => publicKey.Length > 0;

    public async Task<AppRelease?> LatestAsync(bool includesBetas, string architecture, CancellationToken cancellation = default)
    {
        var channel = includesBetas ? "beta" : "stable";
        var address = server.AbsoluteUri.TrimEnd('/') + $"/v1/app/latest?platform={platform}&channel={channel}&arch={architecture}";
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(address));
        appVersion.Tag(request, withDevice: false);
        var reply = await http.SendAsync(request, TimeSpan.FromSeconds(30), cancellation);
        if (reply.Status == 404) return null;
        if (reply.Status != 200)
        {
            log.Write(string.Create(CultureInfo.InvariantCulture, $"update: server answered {reply.Status}"));
            return null;
        }
        return AppRelease.Decoded(reply.Body) ?? throw new UpdateRefused("The update information could not be read.");
    }

    public bool IsNewer(AppRelease release) =>
        long.TryParse(appVersion.Build, NumberStyles.None, CultureInfo.InvariantCulture, out var current) && release.Build > current;

    public bool Runs(AppRelease release) => release.MinimumSystem is not { } minimum || (system ?? Environment.OSVersion.Version) >= minimum;

    public async Task<string> DownloadAsync(AppRelease release, string folder, CancellationToken cancellation = default)
    {
        if (!CanVerify) throw new UpdateRefused("This build has no update key.");
        Directory.CreateDirectory(folder);
        var final = Path.Combine(folder, FileName(release));
        if (File.Exists(final) && IsGenuine(release, final)) return final;

        var partial = final + ".part";
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, release.DownloadUrl);
            var status = await http.DownloadAsync(request, partial, TimeSpan.FromMinutes(30), cancellation);
            if (status != 200) throw new UpdateRefused(string.Create(CultureInfo.InvariantCulture, $"The download answered {status}."));
            if (!IsGenuine(release, partial)) throw new UpdateRefused("The downloaded update did not pass its checks.");
            File.Move(partial, final, overwrite: true);
            return final;
        }
        finally
        {
            File.Delete(partial);
        }
    }

    public string FileName(AppRelease release) => platform == Linux
        ? string.Create(CultureInfo.InvariantCulture, $"Digisensus-Recorder-{release.Version}-{release.Build}.AppImage")
        : release.FileName;

    public bool IsGenuine(AppRelease release, string path)
    {
        if (!CanVerify || new FileInfo(path).Length != release.Length) return false;
        using (var file = File.OpenRead(path))
        {
            var digest = Convert.ToHexStringLower(SHA256.HashData(file));
            if (!string.Equals(digest, release.Sha256, StringComparison.OrdinalIgnoreCase)) return false;
        }
        return Ed25519Signature.VerifyFile(publicKey, path, release.EdSignature);
    }
}
