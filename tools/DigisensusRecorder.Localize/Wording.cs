using System.Text;
using System.Text.RegularExpressions;

namespace DigisensusRecorder.Localize;

public static partial class Wording
{
    private const double SimilarEnough = 0.8;
    private const int ShortestComparedLoosely = 8;

    private static readonly (Regex Platform, string Common)[] PlatformWords =
    [
        (Shortcut(), "shortcut "),
        (Bin(), "bin"),
        (FileManager(), "files"),
        (Bar(), "bar"),
        (Machine(), "machine"),
        (System(), "system"),
        (Leave(), "quit"),
        (Preferences(), "settings"),
    ];

    [GeneratedRegex(@"\{[0-9]+[^}]*\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"[⌘⌃⌥⇧]+|\b(?:Ctrl|Control|Cmd|Command|Alt|Option|Shift)\s*\+\s*", RegexOptions.IgnoreCase)]
    private static partial Regex Shortcut();

    [GeneratedRegex(@"\b(?:Trash|Recycle Bin|Bin)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Bin();

    [GeneratedRegex(@"\b(?:Finder|File Explorer|Explorer)\b", RegexOptions.IgnoreCase)]
    private static partial Regex FileManager();

    [GeneratedRegex(@"\b(?:menu bar|system tray|notification area|taskbar|tray)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Bar();

    [GeneratedRegex(@"\b(?:Mac|PC|computer)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Machine();

    [GeneratedRegex(@"\b(?:macOS|Windows)\b", RegexOptions.IgnoreCase)]
    private static partial Regex System();

    [GeneratedRegex(@"\b(?:Quit|Exit)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Leave();

    [GeneratedRegex(@"\b(?:System Settings|System Preferences|Preferences|Settings)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Preferences();

    public static string? Difference(string windows, string mac)
    {
        if (Letters(windows) == Letters(mac)) return "punctuation or capitals";
        if (Letters(WithoutPlaceholders(windows)) == Letters(WithoutPlaceholders(mac))) return "placeholders";
        var windowsWords = Letters(WithoutPlaceholders(Common(windows)));
        var macWords = Letters(WithoutPlaceholders(Common(mac)));
        if (windowsWords == macWords) return "Mac or Windows wording";
        if (Math.Min(windowsWords.Length, macWords.Length) < ShortestComparedLoosely) return null;
        var similarity = Similarity(windowsWords, macWords);
        return similarity >= SimilarEnough ? $"{similarity:P0} alike" : null;
    }

    public static double Similarity(string first, string second)
    {
        var longest = Math.Max(first.Length, second.Length);
        return longest == 0 ? 1 : 1 - (double)Distance(first, second) / longest;
    }

    private static string WithoutPlaceholders(string text) => Placeholder().Replace(text, " ");

    private static string Common(string text) =>
        PlatformWords.Aggregate(text, (changed, word) => word.Platform.Replace(changed, word.Common));

    private static string Letters(string text)
    {
        var letters = new StringBuilder();
        foreach (var character in text.Replace("&", " and ").ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(character) || character is '{' or '}') letters.Append(character);
            else if (letters.Length > 0 && letters[^1] != ' ') letters.Append(' ');
        }
        return letters.ToString().Trim();
    }

    private static int Distance(string first, string second)
    {
        var previous = Enumerable.Range(0, second.Length + 1).ToArray();
        var current = new int[second.Length + 1];
        for (var row = 1; row <= first.Length; row++)
        {
            current[0] = row;
            for (var column = 1; column <= second.Length; column++)
            {
                var change = previous[column - 1] + (first[row - 1] == second[column - 1] ? 0 : 1);
                current[column] = Math.Min(change, Math.Min(previous[column], current[column - 1]) + 1);
            }
            (previous, current) = (current, previous);
        }
        return previous[second.Length];
    }
}
