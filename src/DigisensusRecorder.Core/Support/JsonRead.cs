using System.Text;
using System.Text.Json;

namespace DigisensusRecorder.Core;

internal static class JsonRead
{
    public static readonly JsonElement EmptyObject = Parse("{}"u8.ToArray()) ?? default;

    public static JsonElement? Parse(byte[] data)
    {
        try
        {
            var hasByteOrderMark = data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF;
            using var document = JsonDocument.Parse(hasByteOrderMark ? data.AsMemory(3) : data.AsMemory());
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static JsonElement? Object(byte[] data) => Parse(data) is { ValueKind: JsonValueKind.Object } root ? root : null;

    public static JsonElement? Object(string text) => Object(Encoding.UTF8.GetBytes(text));

    public static JsonElement? Member(this JsonElement element, string key) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(key, out var value) ? value : null;

    public static string? Str(this JsonElement element, string key) => AsString(element.Member(key));

    public static double? Num(this JsonElement element, string key) => AsDouble(element.Member(key));

    public static long? Int(this JsonElement element, string key) => AsInteger(element.Member(key));

    public static bool? Flag(this JsonElement element, string key) => AsBool(element.Member(key));

    public static JsonElement? Obj(this JsonElement element, string key) =>
        element.Member(key) is { ValueKind: JsonValueKind.Object } value ? value : null;

    public static IReadOnlyList<JsonElement>? Objs(this JsonElement element, string key) => AsObjects(element.Member(key));

    public static string? AsString(JsonElement? value) =>
        value is { ValueKind: JsonValueKind.String } text ? text.GetString() : null;

    public static double? AsDouble(JsonElement? value) => value switch
    {
        { ValueKind: JsonValueKind.Number } number => number.GetDouble(),
        { ValueKind: JsonValueKind.True } => 1,
        { ValueKind: JsonValueKind.False } => 0,
        _ => null,
    };

    public static long? AsInteger(JsonElement? value)
    {
        if (AsDouble(value) is not { } number) return null;
        return number == Math.Floor(number) && Math.Abs(number) < 9e18 ? (long)number : null;
    }

    public static bool? AsBool(JsonElement? value) => value switch
    {
        { ValueKind: JsonValueKind.True } => true,
        { ValueKind: JsonValueKind.False } => false,
        { ValueKind: JsonValueKind.Number } number when number.GetDouble() == 1 => true,
        { ValueKind: JsonValueKind.Number } number when number.GetDouble() == 0 => false,
        _ => null,
    };

    public static IReadOnlyList<JsonElement> AsItems(JsonElement? value) =>
        value is { ValueKind: JsonValueKind.Array } array ? [.. array.EnumerateArray()] : [];

    public static IReadOnlyList<JsonElement>? AsObjects(JsonElement? value)
    {
        if (value is not { ValueKind: JsonValueKind.Array } array) return null;
        var items = array.EnumerateArray().ToList();
        return items.All(item => item.ValueKind == JsonValueKind.Object) ? items : null;
    }

    public static string TextPrefix(byte[] data, int limit) =>
        Encoding.UTF8.GetString(data, 0, Math.Min(data.Length, limit));
}
