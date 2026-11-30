using System.Text.Json;

namespace DigisensusRecorder.Localize;

public sealed class StringCatalog
{
    private static readonly string[] UsableStates = ["translated", "needs_review"];

    private StringCatalog(string sourceLanguage, Dictionary<string, IReadOnlyDictionary<string, CatalogText>> strings)
    {
        SourceLanguage = sourceLanguage;
        Strings = strings;
    }

    public string SourceLanguage { get; }

    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, CatalogText>> Strings { get; }

    public IEnumerable<string> Languages => Strings.Values.SelectMany(localizations => localizations.Keys).Distinct();

    public static StringCatalog Read(string path) => Parse(File.ReadAllBytes(path));

    public static StringCatalog Parse(string json) => Parse(System.Text.Encoding.UTF8.GetBytes(json));

    public static StringCatalog Parse(byte[] json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var sourceLanguage = root.TryGetProperty("sourceLanguage", out var source) ? source.GetString() ?? "en" : "en";
        var strings = new Dictionary<string, IReadOnlyDictionary<string, CatalogText>>(StringComparer.Ordinal);
        foreach (var entry in root.GetProperty("strings").EnumerateObject())
        {
            if (entry.Value.TryGetProperty("shouldTranslate", out var translate) && translate.ValueKind == JsonValueKind.False) continue;
            strings[entry.Name] = Localizations(entry, sourceLanguage);
        }
        return new StringCatalog(sourceLanguage, strings);
    }

    private static Dictionary<string, CatalogText> Localizations(JsonProperty entry, string sourceLanguage)
    {
        var texts = new Dictionary<string, CatalogText>(StringComparer.Ordinal);
        if (!entry.Value.TryGetProperty("localizations", out var localizations)) return texts;
        foreach (var localization in localizations.EnumerateObject())
        {
            var isSource = localization.Name == sourceLanguage;
            if (Text(localization.Value, isSource, entry.Name, localization.Name) is { } text) texts[localization.Name] = text;
        }
        return texts;
    }

    private static CatalogText? Text(JsonElement localization, bool isSource, string key, string language)
    {
        if (localization.TryGetProperty("substitutions", out _))
        {
            throw new FormatException($"Substitutions are not supported: \"{key}\" ({language})");
        }
        if (localization.TryGetProperty("stringUnit", out var unit))
        {
            return Value(unit, isSource) is { } value ? new CatalogText(value) : null;
        }
        if (!localization.TryGetProperty("variations", out var variations)) return null;
        if (!variations.TryGetProperty("plural", out var plural) || variations.EnumerateObject().Count() != 1)
        {
            throw new FormatException($"Only plural variations are supported: \"{key}\" ({language})");
        }
        var forms = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var form in plural.EnumerateObject())
        {
            if (form.Value.TryGetProperty("stringUnit", out var formUnit) && Value(formUnit, isSource) is { } value) forms[form.Name] = value;
        }
        return forms.TryGetValue("other", out var other) ? new CatalogText(other, forms) : null;
    }

    private static string? Value(JsonElement unit, bool isSource)
    {
        var state = unit.TryGetProperty("state", out var stated) ? stated.GetString() : null;
        var value = unit.TryGetProperty("value", out var valued) ? valued.GetString() : null;
        return value is { Length: > 0 } && (isSource || UsableStates.Contains(state)) ? value : null;
    }
}
