using System.Net;
using System.Text.RegularExpressions;

namespace DigisensusRecorder.Localize;

public static partial class SourceStrings
{
    private static readonly string[] BuildFolders = ["bin", "obj"];

    [GeneratedRegex(@"(?<![\w.])L\.T\(")]
    private static partial Regex Call();

    [GeneratedRegex(@"\{app:T\s+(?:'(?<quoted>(?:[^'\\]|\\.)*)'|(?<bare>[^'}][^}]*?))\s*\}")]
    private static partial Regex Markup();

    [GeneratedRegex(@"\\(.)", RegexOptions.Singleline)]
    private static partial Regex MarkupEscape();

    public static IReadOnlyList<SourceString> InFolder(string folder)
    {
        var found = new List<SourceString>();
        var files = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(file => !Path.GetRelativePath(folder, file).Split(Path.DirectorySeparatorChar).Any(BuildFolders.Contains))
            .Order(StringComparer.Ordinal);
        foreach (var file in files)
        {
            var name = Path.GetRelativePath(folder, file).Replace(Path.DirectorySeparatorChar, '/');
            if (file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) found.AddRange(InCSharp(File.ReadAllText(file), name));
            if (file.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase)) found.AddRange(InXaml(File.ReadAllText(file), name));
        }
        return found;
    }

    public static IEnumerable<SourceString> InCSharp(string code, string file) =>
        Call().Matches(code).Select(call =>
            new SourceString(CSharpLiteral.ReadArgument(code, call.Index + call.Length), file, Line(code, call.Index)));

    public static IEnumerable<SourceString> InXaml(string markup, string file) =>
        Markup().Matches(markup).Select(use => new SourceString(MarkupText(use), file, Line(markup, use.Index)));

    private static string MarkupText(Match use)
    {
        var quoted = use.Groups["quoted"];
        var written = WebUtility.HtmlDecode(quoted.Success ? quoted.Value : use.Groups["bare"].Value);
        return MarkupEscape().Replace(written, "$1");
    }

    private static int Line(string text, int index) => text.AsSpan(0, index).Count('\n') + 1;
}
