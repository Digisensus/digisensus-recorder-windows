using System.Security.Cryptography;
using System.Text;

namespace DigisensusRecorder.Core;

public static class AgentSocket
{
    public const int RequestLimit = 1 << 20;
    public const int OpenSlots = 4;

    public static readonly TimeSpan IoTimeout = TimeSpan.FromSeconds(10);

    public static string Name { get; } = NameFor(Environment.UserDomainName, Environment.UserName);

    public static string NameFor(string domain, string user)
    {
        var account = Encoding.UTF8.GetBytes($"{domain}\\{user}".ToLowerInvariant());
        return "DigisensusRecorder.agent." + Convert.ToHexStringLower(SHA256.HashData(account).AsSpan(0, 8));
    }
}
