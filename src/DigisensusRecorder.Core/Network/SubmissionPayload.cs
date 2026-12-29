using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace DigisensusRecorder.Core;

public static class SubmissionPayload
{
    public const string CallTimestamp = "{{call_timestamp}}";
    public const string AppName = "{{app_name}}";

    public static bool IsObject(string text) => Object(text) is not null;

    public static JsonElement? Object(string text) => JsonRead.Object(Encoding.UTF8.GetBytes(text));

    public static IReadOnlyDictionary<string, string> Values(Recording recording, TimeZoneInfo? zone = null) => new Dictionary<string, string>
    {
        [CallTimestamp] = TimeZoneInfo.ConvertTime(recording.StartedAt, zone ?? TimeZoneInfo.Local)
            .ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture),
        [AppName] = recording.SourceLabel ?? recording.SourceBundleID ?? "",
    };

    public static IEnumerable<KeyValuePair<string, string>> Fields(JsonElement payload, IReadOnlyDictionary<string, string> values) =>
        payload.EnumerateObject().SelectMany(member => Fields(member.Name, member.Value, values));

    private static IEnumerable<KeyValuePair<string, string>> Fields(string name, JsonElement value, IReadOnlyDictionary<string, string> values) =>
        value.ValueKind switch
        {
            JsonValueKind.Object => value.EnumerateObject().SelectMany(member => Fields($"{name}[{member.Name}]", member.Value, values)),
            JsonValueKind.Array => value.EnumerateArray().Where(item => !IsLeftOut(item, values))
                .SelectMany((item, index) => Fields(string.Create(CultureInfo.InvariantCulture, $"{name}[{index}]"), item, values)),
            JsonValueKind.Null => [],
            JsonValueKind.String => IsLeftOut(value, values) ? [] : [new(name, Filled(value.GetString() ?? "", values))],
            _ => [new(name, value.GetRawText())],
        };

    public static string Json(JsonElement payload, IReadOnlyDictionary<string, string> values)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            Write(payload, values, writer);
        }
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static void Write(JsonElement value, IReadOnlyDictionary<string, string> values, Utf8JsonWriter writer)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var member in value.EnumerateObject().Where(member => !IsLeftOut(member.Value, values)))
                {
                    writer.WritePropertyName(member.Name);
                    Write(member.Value, values, writer);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in value.EnumerateArray().Where(item => !IsLeftOut(item, values))) Write(item, values, writer);
                writer.WriteEndArray();
                break;
            case JsonValueKind.String:
                writer.WriteStringValue(Filled(value.GetString() ?? "", values));
                break;
            default:
                value.WriteTo(writer);
                break;
        }
    }

    private static bool IsLeftOut(JsonElement value, IReadOnlyDictionary<string, string> values) =>
        value.ValueKind == JsonValueKind.String && values.GetValueOrDefault(value.GetString() ?? "") == "";

    private static string Filled(string text, IReadOnlyDictionary<string, string> values) =>
        values.Aggregate(text, (filled, value) => filled.Replace(value.Key, value.Value));
}
