namespace DigisensusRecorder.Core;

public static class InstallSource
{
    public const string Winget = "winget";

    private static readonly string[] Known = [Winget];

    public static string Distribution(string direct, string platform, string? written)
    {
        var name = written?.Trim().ToLowerInvariant();
        return name is not null && Known.Contains(name) ? $"{platform}-{name}" : direct;
    }
}
