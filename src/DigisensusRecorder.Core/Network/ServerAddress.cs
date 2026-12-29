namespace DigisensusRecorder.Core;

public static class ServerAddress
{
    private static readonly string[] LocalHosts = ["localhost", "127.0.0.1", "::1"];

    public static Uri? Web(string text) =>
        Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" && text == text.Trim() ? uri : null;

    public static Uri? Endpoint(string path, string server)
    {
        if (Parsed(server) is not { } address) return null;
        var addressNamesAPIRoot = address.AbsolutePath.Length > 0 && address.AbsolutePath != "/";
        var appended = addressNamesAPIRoot && path.StartsWith("v1/", StringComparison.Ordinal) ? path[3..] : path;
        return WithPath(address, address.AbsolutePath.TrimEnd('/') + "/" + appended);
    }

    public static IReadOnlyList<Uri> HealthChecks(string server)
    {
        if (Endpoint("health", server) is not { } underAPI) return [];
        var root = WithPath(underAPI, "/health");
        return root.AbsoluteUri == underAPI.AbsoluteUri ? [root] : [root, underAPI];
    }

    public static bool SendsKeyInTheClear(IAIServiceSettings settings) => SendsInTheClear(settings.ApiKey, settings.Server);

    public static bool SendsInTheClear(string key, string server)
    {
        if (key.Length == 0 || !Uri.TryCreate(server.Trim(), UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme != "http" || uri.Host.Length == 0) return false;
        return !LocalHosts.Contains(uri.DnsSafeHost.ToLowerInvariant());
    }

    public static string WithoutCredentials(string address)
    {
        var trimmed = address.Trim();
        var authorityStart = trimmed.IndexOf("://", StringComparison.Ordinal);
        if (authorityStart < 0) return address;
        authorityStart += 3;
        var authorityEnd = trimmed.IndexOfAny(['/', '?', '#'], authorityStart);
        if (authorityEnd < 0) authorityEnd = trimmed.Length;
        var credentialsEnd = trimmed.LastIndexOf('@', authorityEnd - 1, authorityEnd - authorityStart);
        return credentialsEnd < 0 ? address : trimmed[..authorityStart] + trimmed[(credentialsEnd + 1)..];
    }

    public static string ApiRoot(string fromLegacyAddress)
    {
        var trimmed = fromLegacyAddress.Trim();
        if (Parsed(trimmed) is not { } address) return fromLegacyAddress;
        var path = Uri.UnescapeDataString(address.AbsolutePath);
        if (path.Length == 0 || path == "/") return fromLegacyAddress;
        if (path.Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() == "v1") return fromLegacyAddress;
        return (trimmed.EndsWith('/') ? trimmed[..^1] : trimmed) + "/v1";
    }

    internal static Uri ListingAll(Uri models) =>
        new UriBuilder(models) { Query = models.Query.Length > 1 ? models.Query[1..] + "&limit=1000" : "limit=1000" }.Uri;

    private static Uri? Parsed(string server) =>
        Uri.TryCreate(server.Trim(), UriKind.Absolute, out var address) && address.Host.Length > 0 ? address : null;

    private static Uri WithPath(Uri address, string path) => new UriBuilder(address) { Path = path }.Uri;
}
