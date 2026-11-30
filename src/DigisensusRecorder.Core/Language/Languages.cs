using System.Globalization;

namespace DigisensusRecorder.Core;

public static class Languages
{
    public sealed record Choice(string Code, string Name);

    public static IReadOnlyList<(string Code, string Name)> English { get; } =
    [
        ("af", "Afrikaans"), ("sq", "Albanian"), ("am", "Amharic"), ("ar", "Arabic"), ("hy", "Armenian"), ("as", "Assamese"),
        ("az", "Azerbaijani"), ("ba", "Bashkir"), ("eu", "Basque"), ("be", "Belarusian"), ("bn", "Bengali"), ("bs", "Bosnian"),
        ("br", "Breton"), ("bg", "Bulgarian"), ("my", "Burmese"), ("yue", "Cantonese"), ("ca", "Catalan"), ("zh", "Chinese"),
        ("hr", "Croatian"), ("cs", "Czech"), ("da", "Danish"), ("nl", "Dutch"), ("en", "English"), ("et", "Estonian"),
        ("fo", "Faroese"), ("fi", "Finnish"), ("fr", "French"), ("gl", "Galician"), ("ka", "Georgian"), ("de", "German"),
        ("el", "Greek"), ("gu", "Gujarati"), ("ht", "Haitian Creole"), ("ha", "Hausa"), ("haw", "Hawaiian"), ("he", "Hebrew"),
        ("hi", "Hindi"), ("hu", "Hungarian"), ("is", "Icelandic"), ("id", "Indonesian"), ("it", "Italian"), ("ja", "Japanese"),
        ("jw", "Javanese"), ("kn", "Kannada"), ("kk", "Kazakh"), ("km", "Khmer"), ("ko", "Korean"), ("lo", "Lao"),
        ("la", "Latin"), ("lv", "Latvian"), ("ln", "Lingala"), ("lt", "Lithuanian"), ("lb", "Luxembourgish"), ("mk", "Macedonian"),
        ("mg", "Malagasy"), ("ms", "Malay"), ("ml", "Malayalam"), ("mt", "Maltese"), ("mi", "Maori"), ("mr", "Marathi"),
        ("mn", "Mongolian"), ("ne", "Nepali"), ("no", "Norwegian"), ("nn", "Norwegian Nynorsk"), ("oc", "Occitan"), ("ps", "Pashto"),
        ("fa", "Persian"), ("pl", "Polish"), ("pt", "Portuguese"), ("pa", "Punjabi"), ("ro", "Romanian"), ("ru", "Russian"),
        ("sa", "Sanskrit"), ("sr", "Serbian"), ("sn", "Shona"), ("sd", "Sindhi"), ("si", "Sinhala"), ("sk", "Slovak"),
        ("sl", "Slovenian"), ("so", "Somali"), ("es", "Spanish"), ("su", "Sundanese"), ("sw", "Swahili"), ("sv", "Swedish"),
        ("tl", "Tagalog"), ("tg", "Tajik"), ("ta", "Tamil"), ("tt", "Tatar"), ("te", "Telugu"), ("th", "Thai"),
        ("bo", "Tibetan"), ("tr", "Turkish"), ("tk", "Turkmen"), ("uk", "Ukrainian"), ("ur", "Urdu"), ("uz", "Uzbek"),
        ("vi", "Vietnamese"), ("cy", "Welsh"), ("yi", "Yiddish"), ("yo", "Yoruba"),
    ];

    public static IReadOnlyList<string> Codes { get; } = [.. English.Select(language => language.Code)];

    public static CultureInfo AppCulture => Culture(L.Language) ?? CultureInfo.InvariantCulture;

    public static string? EnglishName(string code) =>
        English.FirstOrDefault(language => language.Code == code) is { Name: { } name } ? name : null;

    public static string Name(string code, CultureInfo culture) => Shown(culture, () => Name(code, culture, DisplayName));

    public static string Name(string code, CultureInfo culture, Func<string, string?> localized)
    {
        if (localized(code) is not { Length: > 0 } name || string.Equals(name, code, StringComparison.OrdinalIgnoreCase))
        {
            return EnglishName(code) ?? code;
        }
        var first = StringInfo.GetNextTextElement(name);
        return culture.TextInfo.ToUpper(first) + name[first.Length..];
    }

    public static IReadOnlyList<Choice> All() => All(AppCulture);

    public static IReadOnlyList<Choice> All(CultureInfo culture) => Sorted(Codes, culture);

    public static IReadOnlyList<Choice> Choices(string including) => Choices(including, AppCulture);

    public static IReadOnlyList<Choice> Choices(string including, CultureInfo culture)
    {
        var listed = including.Length == 0 || Codes.Contains(including) ? Codes : [.. Codes, including];
        return [new Choice("", L.T("Detect automatically")), .. Sorted(listed, culture)];
    }

    private static IReadOnlyList<Choice> Sorted(IReadOnlyList<string> codes, CultureInfo culture) => Shown(culture, () =>
        (IReadOnlyList<Choice>)[.. codes.Select(code => new Choice(code, Name(code, culture, DisplayName)))
            .OrderBy(choice => choice.Name, StringComparer.Create(culture, CompareOptions.IgnoreCase))]);

    private static string? DisplayName(string code) => Culture(code)?.DisplayName;

    private static T Shown<T>(CultureInfo culture, Func<T> read)
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = culture;
            return read();
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    private static CultureInfo? Culture(string code)
    {
        try
        {
            return CultureInfo.GetCultureInfo(code);
        }
        catch (CultureNotFoundException)
        {
            return null;
        }
    }
}
