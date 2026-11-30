using System.Text.Json;

namespace DigisensusRecorder.Core;

public sealed class InMemorySettingsStore : ISettingsStore
{
    private readonly Dictionary<string, JsonElement> values = [];
    private readonly Lock gate = new();

    public JsonElement? Get(string key)
    {
        lock (gate) return values.TryGetValue(key, out var value) ? value : null;
    }

    public void Set(string key, JsonElement value)
    {
        lock (gate) values[key] = value.Clone();
    }

    public void Remove(string key)
    {
        lock (gate) values.Remove(key);
    }
}
