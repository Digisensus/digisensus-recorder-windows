using System.Security.Cryptography;
using System.Text;

namespace DigisensusRecorder.Core;

public static class AgentSocket
{
    public const int RequestLimit = 1 << 20;
    public const int OpenSlots = 4;

    public static readonly TimeSpan IoTimeout = TimeSpan.FromSeconds(10);

    public static string Name { get; } =
        UnixPath(Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR")) ?? NameFor(Environment.UserDomainName, Environment.UserName);

    public static string? UnixPath(string? runtimeFolder) =>
        OperatingSystem.IsWindows() || string.IsNullOrEmpty(runtimeFolder) || !Path.IsPathRooted(runtimeFolder)
            ? null
            : Path.Combine(runtimeFolder, "digisensus-recorder", "agent.sock");

    public static string NameFor(string domain, string user)
    {
        var account = Encoding.UTF8.GetBytes($"{domain}\\{user}".ToLowerInvariant());
        return "DigisensusRecorder.agent." + Convert.ToHexStringLower(SHA256.HashData(account).AsSpan(0, 8));
    }
}
