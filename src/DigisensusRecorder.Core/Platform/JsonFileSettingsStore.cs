using System.Text.Json;

namespace DigisensusRecorder.Core;

public sealed class JsonFileSettingsStore : ISettingsStore
{
    private readonly string path;
    private readonly Dictionary<string, JsonElement> values = [];
    private readonly Lock gate = new();

    public JsonFileSettingsStore(string path)
    {
        this.path = path;
        if (!File.Exists(path)) return;
        try
        {
            if (JsonRead.Object(File.ReadAllBytes(path)) is not { } saved) return;
            foreach (var member in saved.EnumerateObject()) values[member.Name] = member.Value.Clone();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    public JsonElement? Get(string key)
    {
        lock (gate) return values.TryGetValue(key, out var value) ? value : null;
    }

    public void Set(string key, JsonElement value)
    {
        lock (gate)
        {
            values[key] = value.Clone();
            Save();
        }
    }

    public void Remove(string key)
    {
        lock (gate)
        {
            if (values.Remove(key)) Save();
        }
    }

    private void Save()
    {
        var folder = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
        var partial = path + ".part";
        using (var file = File.Create(partial))
        using (var writer = new Utf8JsonWriter(file, FileFormat))
        {
            writer.WriteStartObject();
            foreach (var (key, value) in values.OrderBy(entry => entry.Key, StringComparer.Ordinal))
            {
                writer.WritePropertyName(key);
                value.WriteTo(writer);
            }
            writer.WriteEndObject();
        }
        File.Move(partial, path, overwrite: true);
    }

    private static readonly JsonWriterOptions FileFormat = new()
    {
        Indented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
}
