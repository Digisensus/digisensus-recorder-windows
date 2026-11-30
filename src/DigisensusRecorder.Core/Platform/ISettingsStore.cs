using System.Text.Json;

namespace DigisensusRecorder.Core;

public interface ISettingsStore
{
    JsonElement? Get(string key);

    void Set(string key, JsonElement value);

    void Remove(string key);
}

public static class SettingsStoreExtensions
{
    public static string? GetString(this ISettingsStore settings, string key) => JsonRead.AsString(settings.Get(key));

    public static bool GetBool(this ISettingsStore settings, string key) => settings.GetOptionalBool(key) ?? false;

    public static bool? GetOptionalBool(this ISettingsStore settings, string key) => JsonRead.AsBool(settings.Get(key));

    public static long? GetInteger(this ISettingsStore settings, string key) => JsonRead.AsInteger(settings.Get(key));

    public static IReadOnlyList<string>? GetStrings(this ISettingsStore settings, string key)
    {
        if (settings.Get(key) is not { ValueKind: JsonValueKind.Array } array) return null;
        var strings = JsonRead.AsItems(array).Select(item => JsonRead.AsString(item)).ToList();
        return strings.Contains(null) ? null : [.. strings.OfType<string>()];
    }

    public static IReadOnlyList<long>? GetIntegers(this ISettingsStore settings, string key)
    {
        if (settings.Get(key) is not { ValueKind: JsonValueKind.Array } array) return null;
        var integers = JsonRead.AsItems(array).Select(item => JsonRead.AsInteger(item)).ToList();
        return integers.Contains(null) ? null : [.. integers.Select(integer => integer!.Value)];
    }

    public static void Set(this ISettingsStore settings, string key, string value) => settings.Set(key, Element(value));

    public static void Set(this ISettingsStore settings, string key, bool value) => settings.Set(key, Element(value));

    public static void Set(this ISettingsStore settings, string key, long value) => settings.Set(key, Element(value));

    public static void Set(this ISettingsStore settings, string key, IEnumerable<string> values) => settings.Set(key, Element(values.ToList()));

    public static void Set(this ISettingsStore settings, string key, IEnumerable<long> values) =>
        settings.Set(key, Element(values.Select(value => (object?)value).ToList()));

    public static void Set(this ISettingsStore settings, string key, IReadOnlyDictionary<string, object?> members) =>
        settings.Set(key, Element(members));

    private static JsonElement Element(object value) =>
        JsonRead.Parse(System.Text.Encoding.UTF8.GetBytes(JsonText.Compact(value))) ?? default;
}
