namespace DigisensusRecorder.Core;

public sealed class InMemorySecretStore : ISecretStore
{
    private readonly Dictionary<string, string> values = [];
    private readonly Lock gate = new();

    public string? Get(string key)
    {
        lock (gate) return values.GetValueOrDefault(key);
    }

    public void Set(string key, string value)
    {
        lock (gate) values[key] = value;
    }

    public void Delete(string key)
    {
        lock (gate) values.Remove(key);
    }
}
