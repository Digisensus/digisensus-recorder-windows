namespace DigisensusRecorder.Core;

public sealed record TopicGroup<TItem>(string Id, string? Topic, IReadOnlyList<(int Index, TItem Item)> Entries);

public static class TopicGroup
{
    public static IReadOnlyList<TopicGroup<TItem>> Grouping<TItem>(
        IReadOnlyList<TItem> items, Func<TItem, string?> topic, Func<TItem, bool>? include = null)
    {
        var entries = items.Select((item, index) => (Index: index, Item: item))
            .Where(entry => include is null || include(entry.Item)).ToList();
        var names = new Dictionary<string, string>();
        var order = new List<string>();
        var buckets = new Dictionary<string, List<(int Index, TItem Item)>>();
        foreach (var entry in entries)
        {
            var name = topic(entry.Item)?.TrimWhitespaces() ?? "";
            var key = name.Lowercased();
            if (!buckets.TryGetValue(key, out var bucket))
            {
                order.Add(key);
                names[key] = name;
                buckets[key] = bucket = [];
            }
            bucket.Add(entry);
        }
        if (order.Count <= 1 || entries.Count < 6) return [new TopicGroup<TItem>("", null, entries)];
        return [.. order.Select(key => new TopicGroup<TItem>(key, names[key].Length == 0 ? L.T("Other") : names[key], buckets[key]))];
    }
}
