using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;

namespace DigisensusRecorder.Core;

internal sealed class Translations
{
    public const string English = "en";

    private static readonly string[] Sets = ["Strings", "WindowsStrings"];

    private static readonly ConcurrentDictionary<string, Translations> Loaded = new(StringComparer.Ordinal);
    private static readonly int Categories = Enum.GetValues<PluralCategory>().Length;
    private static volatile Func<string, Stream?>? platformStrings;

    private readonly FrozenDictionary<string, Translation> entries;
    private readonly Func<PluralOperands, PluralCategory> plural;
    private readonly Translations? fallback;

    private Translations(string code)
    {
        Code = code;
        entries = Read(code);
        plural = PluralRules.For(code);
        fallback = code == English ? null : For(English);
    }

    public string Code { get; }

    public IReadOnlyDictionary<string, Translation> Entries => entries;

    public static Translations For(string code) => Loaded.GetOrAdd(code, static code => new Translations(code));

    public static void UsePlatformStrings(Func<string, Stream?>? ofLanguage)
    {
        platformStrings = ofLanguage;
        Loaded.Clear();
    }

    public PluralCategory Category(object? number) =>
        PluralOperands.Of(number) is { } operands ? plural(operands) : PluralCategory.Other;

    public string Text(string english) =>
        entries.TryGetValue(english, out var translation) ? translation.Other : fallback?.Text(english) ?? english;

    public string Format(string english, object?[] arguments)
    {
        if (entries.TryGetValue(english, out var translation) && Formatted(Chosen(translation.For(arguments), arguments), arguments) is { } text)
        {
            return text;
        }
        return fallback?.Format(english, arguments) ?? string.Format(CultureInfo.InvariantCulture, english, arguments);
    }

    private string Chosen(Translation translation, object?[] arguments) =>
        translation.IsPlural && PluralOperands.FirstOf(arguments) is { } number ? translation.For(plural(number)) : translation.Other;

    private static string? Formatted(string format, object?[] arguments)
    {
        try
        {
            return string.Format(CultureInfo.InvariantCulture, format, arguments);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static FrozenDictionary<string, Translation> Read(string code)
    {
        var read = new Dictionary<string, Translation>(StringComparer.Ordinal);
        foreach (var set in Sets)
        {
            using var stream = typeof(Translations).Assembly.GetManifestResourceStream($"{set}.{code}.json");
            Add(stream, read);
        }
        using var ofPlatform = platformStrings?.Invoke(code);
        Add(ofPlatform, read);
        return read.ToFrozenDictionary(StringComparer.Ordinal);
    }

    private static void Add(Stream? written, Dictionary<string, Translation> read)
    {
        if (written is null) return;
        using var document = JsonDocument.Parse(written);
        foreach (var entry in document.RootElement.EnumerateObject())
        {
            if (Entry(entry.Value) is { } translation) read[entry.Name] = translation;
        }
    }

    private static Translation? Entry(JsonElement written)
    {
        if (Text(written) is { } text) return text;
        if (written.ValueKind != JsonValueKind.Object) return null;
        var byArgumentKinds = new List<(string, Translation)>();
        foreach (var variant in written.EnumerateObject())
        {
            if (Text(variant.Value) is { } translation) byArgumentKinds.Add((variant.Name, translation));
        }
        return byArgumentKinds.Count > 0 ? new Translation([.. byArgumentKinds]) : null;
    }

    private static Translation? Text(JsonElement written)
    {
        if (written.ValueKind == JsonValueKind.String) return new Translation(written.GetString() ?? "");
        if (written.ValueKind != JsonValueKind.Object) return null;
        var forms = new string?[Categories];
        foreach (var form in written.EnumerateObject())
        {
            if (form.Value.ValueKind != JsonValueKind.String || !Category(form.Name, out var category)) return null;
            forms[(int)category] = form.Value.GetString();
        }
        return forms[(int)PluralCategory.Other] is { } other ? new Translation(other, forms) : null;
    }

    private static bool Category(string name, out PluralCategory category) =>
        Enum.TryParse(name, ignoreCase: true, out category) && Enum.IsDefined(category) && !char.IsAsciiDigit(name[0]);
}
