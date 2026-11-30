using System.Text.Json;

namespace DigisensusRecorder.Core;

public static class AgentJson
{
    public static string Compact(object? value) => JsonText.Compact(value);

    public static string Pretty(object? value) => JsonText.Pretty(value);

    public static string Render(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object or JsonValueKind.Array => JsonText.Pretty(Value(value)),
        JsonValueKind.String => value.GetString() ?? "",
        _ => value.GetRawText(),
    };

    public static JsonElement? Object(string text) => JsonRead.Object(text);

    public static JsonElement? Member(JsonElement value, string key) => value.Member(key);

    public static string? Text(JsonElement value, string key) => value.Str(key);

    public static Dictionary<string, object?> Members(JsonElement? value)
    {
        var members = new Dictionary<string, object?>();
        if (value is not { ValueKind: JsonValueKind.Object } container) return members;
        foreach (var member in container.EnumerateObject()) members[member.Name] = Value(member.Value);
        return members;
    }

    public static object? Value(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => Members(value),
        JsonValueKind.Array => value.EnumerateArray().Select(Value).ToList(),
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number => value.TryGetInt64(out var integer) ? integer : (object)value.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null,
    };
}
