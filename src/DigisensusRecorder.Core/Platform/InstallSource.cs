namespace DigisensusRecorder.Core;

public static class InstallSource
{
    public const string Winget = "winget";

    private const int LongestName = 16;

    public static string Distribution(string direct, string platform, string? written, IReadOnlyCollection<string>? known = null)
    {
        var name = written?.Trim().ToLowerInvariant() ?? "";
        var named = known?.Contains(name) ?? IsName(name);
        return named ? $"{platform}-{name}" : direct;
    }

    private static bool IsName(string text) =>
        text.Length is >= 2 and <= LongestName && text.All(letter => letter is >= 'a' and <= 'z');
}
