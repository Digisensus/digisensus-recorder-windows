namespace DigisensusRecorder.Core;

public sealed record SearchResult(Recording Recording, string? Snippet)
{
    public long Id => Recording.RowID;
}

public static class LibraryQueries
{
    public static bool PassesFilters(Recording recording, IReadOnlySet<string> sourceFilter, IReadOnlySet<string> tagFilter) =>
        (sourceFilter.Count == 0 || sourceFilter.Contains(recording.SourceKey))
        && (tagFilter.Count == 0 || recording.Tags.Any(tagFilter.Contains));

    public static IReadOnlyList<Recording> Filtered(
        IEnumerable<Recording> recordings, IReadOnlySet<string> sourceFilter, IReadOnlySet<string> tagFilter) =>
        [.. recordings.Where(recording => PassesFilters(recording, sourceFilter, tagFilter))];

    public static IReadOnlyList<Recording> OnDay(IEnumerable<Recording> recordings, DateOnly day, LocalCalendar? calendar = null)
    {
        var local = calendar ?? LocalCalendar.Current;
        return [.. recordings.Where(recording => local.Day(recording.StartedAt) == day)];
    }

    public static DateOnly LatestDay(IReadOnlyList<Recording> recordings, DateTimeOffset now, LocalCalendar? calendar = null)
    {
        var local = calendar ?? LocalCalendar.Current;
        var today = local.Day(now);
        if (recordings.Count == 0 || recordings.Any(recording => local.Day(recording.StartedAt) == today)) return today;
        return local.Day(recordings[0].StartedAt);
    }

    public static IReadOnlyList<string> AllTags(IEnumerable<Recording> recordings) =>
    [
        .. recordings.SelectMany(recording => recording.Tags).GroupBy(tag => tag, StringComparer.Ordinal)
            .OrderByDescending(group => group.Count()).ThenBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => group.Key),
    ];

    public static IReadOnlyList<string>? TagsAdding(string tag, Recording recording, IReadOnlyList<string> allTags)
    {
        var added = tag.Trim();
        if (added.Length == 0 || recording.Tags.Any(existing => Strings.SameIgnoringCase(existing, added))) return null;
        var known = allTags.FirstOrDefault(existing => Strings.SameIgnoringCase(existing, added));
        return [.. recording.Tags, known ?? added];
    }

    public static Recording? NeighbourOf(Recording recording, IReadOnlyList<Recording> visible)
    {
        var index = visible.ToList().FindIndex(listed => listed.Id == recording.Id);
        if (index < 0) return null;
        return index + 1 < visible.Count ? visible[index + 1] : index > 0 ? visible[index - 1] : null;
    }

    public static IReadOnlyList<SearchResult> SearchResults(
        string searchText, IReadOnlyList<Recording> filteredRecordings, IReadOnlyList<TranscriptSearchHit> searchHits)
    {
        var query = searchText.TrimWhitespaces();
        if (query.Length == 0) return [];
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var snippets = new Dictionary<long, string>();
        foreach (var hit in searchHits) snippets.TryAdd(hit.Recording.RowID, hit.Snippet);
        return [.. filteredRecordings.Select(recording =>
        {
            var text = string.Join(" ", recording.Heading, recording.ChannelName, recording.SummaryShort ?? "",
                recording.SummaryLong ?? "", recording.Notes ?? "", string.Join(" ", recording.Tags));
            var snippet = snippets.GetValueOrDefault(recording.RowID);
            return snippet is not null || words.All(text.LocalizedStandardContains) ? new SearchResult(recording, snippet) : null;
        }).OfType<SearchResult>()];
    }
}
