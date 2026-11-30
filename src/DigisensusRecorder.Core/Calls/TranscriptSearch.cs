using System.Globalization;

namespace DigisensusRecorder.Core;

public sealed record TranscriptMatch(int Segment, int Start, int Length)
{
    public string Of(string text) => text.Substring(Start, Length);
}

public static class TranscriptSearch
{
    public const CompareOptions Options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace | CompareOptions.IgnoreWidth;

    public static IReadOnlyList<TranscriptMatch> Matches(string query, IReadOnlyList<TranscriptSegment> segments)
    {
        var trimmed = query.Trim();
        if (trimmed.Length == 0) return [];
        return [.. segments.SelectMany((segment, index) =>
            Ranges(trimmed, segment.Text).Select(range => new TranscriptMatch(index, range.Start, range.Length)))];
    }

    public static IReadOnlyList<(int Start, int Length)> Ranges(string query, string text)
    {
        var found = new List<(int Start, int Length)>();
        var rest = 0;
        while (rest < text.Length)
        {
            var start = CultureInfo.InvariantCulture.CompareInfo.IndexOf(text.AsSpan(rest), query, Options, out var length);
            if (start < 0 || length == 0) break;
            found.Add((rest + start, length));
            rest += start + length;
        }
        return found;
    }

    public static int? SpokenSegment(double time, IReadOnlyList<TranscriptSegment> segments)
    {
        var low = 0;
        var high = segments.Count;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (segments[middle].StartTime <= time + 0.05) low = middle + 1;
            else high = middle;
        }
        return low == 0 ? null : low - 1;
    }
}
