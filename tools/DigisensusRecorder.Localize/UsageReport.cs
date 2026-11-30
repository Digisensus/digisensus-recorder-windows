using System.Text;

namespace DigisensusRecorder.Localize;

public sealed class UsageReport
{
    public sealed record NearMiss(string Windows, string Mac, string Difference, IReadOnlyList<SourceString> Uses);

    public UsageReport(IEnumerable<SourceString> sourceStrings, IEnumerable<string> macKeys)
    {
        var mac = macKeys.ToHashSet(StringComparer.Ordinal);
        var uses = sourceStrings.ToList();
        Unreadable = [.. uses.Where(use => use.Text is null)];
        var used = uses.Where(use => use.Text is not null).GroupBy(use => use.Text!, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal).ToList();
        Used = used.Count;
        Matched = [.. used.Where(group => mac.Contains(group.Key)).Select(group => group.Key)];
        var nearMisses = new List<NearMiss>();
        var windowsOnly = new List<(string, IReadOnlyList<SourceString>)>();
        foreach (var group in used.Where(group => !mac.Contains(group.Key)))
        {
            if (Closest(group.Key, mac) is (var key, var difference)) nearMisses.Add(new NearMiss(group.Key, key, difference, [.. group]));
            else windowsOnly.Add((group.Key, [.. group]));
        }
        NearMisses = nearMisses;
        WindowsOnly = windowsOnly;
        MacOnly = [.. mac.Except(Matched).Order(StringComparer.Ordinal)];
    }

    public int Used { get; }

    public IReadOnlyList<string> Matched { get; }

    public IReadOnlyList<NearMiss> NearMisses { get; }

    public IReadOnlyList<(string Text, IReadOnlyList<SourceString> Uses)> WindowsOnly { get; }

    public IReadOnlyList<string> MacOnly { get; }

    public IReadOnlyList<SourceString> Unreadable { get; }

    public string Summary =>
        $"Strings in the Windows code: {Used}. In the Mac catalog: {Matched.Count}. Close to a Mac string: {NearMisses.Count}. "
        + $"Only on Windows: {WindowsOnly.Count}. Mac strings not used on Windows: {MacOnly.Count}. "
        + $"Calls that pass something other than a string literal: {Unreadable.Count}.";

    public string Text()
    {
        var text = new StringBuilder();
        text.AppendLine(Summary).AppendLine();
        text.AppendLine($"== Close to a Mac string, probably should reuse it ({NearMisses.Count}) ==").AppendLine();
        foreach (var miss in NearMisses)
        {
            text.AppendLine($"Windows: {Shown(miss.Windows)}");
            text.AppendLine($"Mac:     {Shown(miss.Mac)}");
            text.AppendLine($"         {miss.Difference}; {Places(miss.Uses)}").AppendLine();
        }
        text.AppendLine($"== Only on Windows, not translated ({WindowsOnly.Count}) ==").AppendLine();
        foreach (var (windows, uses) in WindowsOnly) text.AppendLine($"{Shown(windows)}    {Places(uses)}");
        text.AppendLine().AppendLine($"== Calls that pass something other than a string literal ({Unreadable.Count}) ==").AppendLine();
        foreach (var use in Unreadable) text.AppendLine(use.Place);
        text.AppendLine().AppendLine($"== Mac strings not used on Windows ({MacOnly.Count}) ==").AppendLine();
        foreach (var key in MacOnly) text.AppendLine(Shown(key));
        return text.ToString();
    }

    private static (string Key, string Difference)? Closest(string windows, HashSet<string> mac)
    {
        (string Key, string Difference, double Likeness)? closest = null;
        foreach (var key in mac)
        {
            if (Wording.Difference(windows, key) is not { } difference) continue;
            var likeness = Wording.Similarity(windows, key);
            if (closest is null || likeness > closest.Value.Likeness
                || (likeness == closest.Value.Likeness && string.CompareOrdinal(key, closest.Value.Key) < 0))
            {
                closest = (key, difference, likeness);
            }
        }
        return closest is { } found ? (found.Key, found.Difference) : null;
    }

    private static string Shown(string text) => "\"" + text.Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\"", "\\\"") + "\"";

    private static string Places(IEnumerable<SourceString> uses) => string.Join(", ", uses.Select(use => use.Place));
}
