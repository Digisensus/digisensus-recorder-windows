using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace DigisensusRecorder.Localize;

public sealed class LanguageResources
{
    private static readonly string[] PluralOrder = ["zero", "one", "two", "few", "many", "other"];

    private sealed record Source(string CatalogKey, IReadOnlyList<FormatArgument> Arguments)
    {
        public string Kinds => ArgumentKinds(Arguments);
    }

    private readonly Dictionary<string, SortedDictionary<string, ResourceEntry>> languages = new(StringComparer.Ordinal);
    private readonly List<string> problems = [];
    private readonly SortedDictionary<string, List<Source>> sources = new(StringComparer.Ordinal);

    public LanguageResources(StringCatalog catalog, IEnumerable<string> codes)
    {
        foreach (var code in codes) languages[code] = new SortedDictionary<string, ResourceEntry>(StringComparer.Ordinal);
        foreach (var language in catalog.Languages.Where(language => !languages.ContainsKey(language)).Order(StringComparer.Ordinal))
        {
            problems.Add($"The catalog has the language \"{language}\", which the app does not offer.");
        }
        foreach (var catalogKey in catalog.Strings.Keys.Order(StringComparer.Ordinal)) Register(catalogKey);
        foreach (var (key, variants) in sources)
        {
            if (variants.Select(variant => variant.Kinds).Distinct().Count() < variants.Count)
            {
                problems.Add($"Catalog strings that become \"{key}\" cannot be told apart: "
                    + string.Join(", ", variants.Select(variant => $"\"{variant.CatalogKey}\"")));
                continue;
            }
            foreach (var code in languages.Keys) Add(key, variants, catalog, code);
        }
    }

    public IReadOnlyList<string> Problems => problems;

    public IReadOnlyCollection<string> Keys => sources.Keys;

    public IEnumerable<string> Codes => languages.Keys;

    public IReadOnlyDictionary<string, ResourceEntry> For(string code) => languages[code];

    public static string Key(string catalogKey) => PrintfFormat.ToDotNet(catalogKey);

    public static string ArgumentKinds(IEnumerable<FormatArgument> arguments) =>
        string.Join(' ', arguments.OrderBy(argument => argument.Index).Select(argument => argument.Kind.ToString().ToLowerInvariant()));

    public string Json(string code)
    {
        var entries = languages[code].Select(entry => Quoted(entry.Key) + ": " + Json(entry.Value));
        return "{\n" + string.Join(",\n", entries) + "\n}\n";
    }

    public void Write(string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (var code in languages.Keys)
        {
            File.WriteAllText(Path.Combine(folder, code + ".json"), Json(code), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
    }

    private void Register(string catalogKey)
    {
        try
        {
            var arguments = PrintfFormat.Arguments(catalogKey);
            var key = PrintfFormat.ToDotNet(catalogKey, arguments.Count > 0);
            if (!sources.TryGetValue(key, out var variants)) sources[key] = variants = [];
            variants.Add(new Source(catalogKey, arguments));
        }
        catch (FormatException error)
        {
            problems.Add(error.Message);
        }
    }

    private void Add(string key, List<Source> variants, StringCatalog catalog, string code)
    {
        var translated = new List<KeyValuePair<string, CatalogText>>();
        foreach (var variant in variants)
        {
            if (!catalog.Strings[variant.CatalogKey].TryGetValue(code, out var text)) continue;
            if (Converted(text, variant, code) is { } converted) translated.Add(new(variant.Kinds, converted));
        }
        if (translated.Count == 0) return;
        var allTheSame = translated.All(variant => Json(variant.Value) == Json(translated[0].Value));
        var entry = new ResourceEntry(allTheSame ? [translated[0]] : translated);
        var repeatsTheKey = code == catalog.SourceLanguage && allTheSame && entry.First.Plural is null && entry.First.Other == key;
        if (!repeatsTheKey) languages[code][key] = entry;
    }

    private CatalogText? Converted(CatalogText text, Source source, string code)
    {
        try
        {
            foreach (var value in text.Texts)
            {
                var unexpected = PrintfFormat.Arguments(value).FirstOrDefault(argument => !source.Arguments.Contains(argument));
                if (unexpected is not null)
                {
                    problems.Add($"{code}: \"{value}\" uses argument {unexpected.Index + 1} as {unexpected.Kind}, which \"{source.CatalogKey}\" does not have.");
                    return null;
                }
            }
            return text.Converted(value => PrintfFormat.ToDotNet(value, source.Arguments.Count > 0));
        }
        catch (FormatException error)
        {
            problems.Add($"{code}: {error.Message}");
            return null;
        }
    }

    private static string Json(ResourceEntry entry)
    {
        if (entry.ByArgumentKinds.Count == 1) return Json(entry.First);
        return "{" + string.Join(", ", entry.ByArgumentKinds.Select(variant => Quoted(variant.Key) + ": " + Json(variant.Value))) + "}";
    }

    private static string Json(CatalogText text)
    {
        if (text.Plural is null) return Quoted(text.Other);
        var forms = text.Plural.OrderBy(form => Array.IndexOf(PluralOrder, form.Key)).Select(form => Quoted(form.Key) + ": " + Quoted(form.Value));
        return "{" + string.Join(", ", forms) + "}";
    }

    private static string Quoted(string text) => "\"" + JsonEncodedText.Encode(text, JavaScriptEncoder.UnsafeRelaxedJsonEscaping) + "\"";
}
