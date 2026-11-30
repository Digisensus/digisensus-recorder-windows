using System.Globalization;
using System.Text;

namespace DigisensusRecorder.Core;

public static class AppLanguage
{
    private sealed record Known(string Code, string NativeName, string EnglishName, string Script);

    private static readonly Known[] Languages =
    [
        new("ar", "العربية", "Arabic", "Arab"),
        new("cs", "Čeština", "Czech", "Latn"),
        new("da", "Dansk", "Danish", "Latn"),
        new("de", "Deutsch", "German", "Latn"),
        new("en", "English", "English", "Latn"),
        new("es", "Español", "Spanish", "Latn"),
        new("fr", "Français", "French", "Latn"),
        new("he", "עברית", "Hebrew", "Hebr"),
        new("hi", "हिन्दी", "Hindi", "Deva"),
        new("id", "Bahasa Indonesia", "Indonesian", "Latn"),
        new("it", "Italiano", "Italian", "Latn"),
        new("ja", "日本語", "Japanese", "Jpan"),
        new("ko", "한국어", "Korean", "Kore"),
        new("lt", "Lietuvių", "Lithuanian", "Latn"),
        new("nl", "Nederlands", "Dutch", "Latn"),
        new("pl", "Polski", "Polish", "Latn"),
        new("pt-BR", "Português (Brasil)", "Portuguese (Brazil)", "Latn"),
        new("ru", "Русский", "Russian", "Cyrl"),
        new("sv", "Svenska", "Swedish", "Latn"),
        new("th", "ไทย", "Thai", "Thai"),
        new("tr", "Türkçe", "Turkish", "Latn"),
        new("uk", "Українська", "Ukrainian", "Cyrl"),
        new("vi", "Tiếng Việt", "Vietnamese", "Latn"),
        new("zh-Hans", "简体中文", "Chinese, Simplified", "Hans"),
        new("zh-Hant", "繁體中文", "Chinese, Traditional", "Hant"),
    ];

    private static readonly string[] RightToLeft = ["ar", "he"];
    private static readonly string[] TraditionalChineseRegions = ["TW", "HK", "MO"];

    public static IReadOnlyList<string> Codes { get; } = [.. Languages.Select(language => language.Code)];

    public static IReadOnlyList<string> ByNativeName =>
        [.. Codes.OrderBy(NativeName, Comparer<string>.Create(Strings.LocalizedStandardCompare))];

    public static string? Supported(string identifier)
    {
        if (Codes.Contains(identifier)) return identifier;
        var subtags = identifier.Split('-', '_');
        var language = subtags[0].ToLowerInvariant() switch
        {
            "iw" => "he",
            "in" => "id",
            var code => code,
        };
        var script = subtags.Skip(1).FirstOrDefault(subtag => subtag.Length == 4 && subtag.All(char.IsAsciiLetter));
        var region = subtags.Skip(1).FirstOrDefault(subtag => subtag.Length == 2 && subtag.All(char.IsAsciiLetter));
        script ??= language == "zh"
            ? TraditionalChineseRegions.Contains(region?.ToUpperInvariant()) ? "Hant" : "Hans"
            : Languages.FirstOrDefault(known => LanguageOf(known.Code) == language)?.Script;
        return Languages.FirstOrDefault(known =>
            LanguageOf(known.Code) == language && string.Equals(known.Script, script, StringComparison.OrdinalIgnoreCase))?.Code;
    }

    public static string Shown(string choice, IEnumerable<string> systemLanguages) =>
        choice.Length == 0 ? systemLanguages.Select(Supported).FirstOrDefault(code => code is not null) ?? "en" : choice;

    public static string NativeName(string code) =>
        Languages.FirstOrDefault(language => language.Code == code)?.NativeName ?? Culture(code)?.NativeName ?? code;

    public static string EnglishName(string code) =>
        Languages.FirstOrDefault(language => language.Code == code)?.EnglishName ?? Culture(code)?.EnglishName ?? code;

    public static bool IsRightToLeft(string code) => RightToLeft.Contains(LanguageOf(code));

    public static string LanguageOf(string identifier) => identifier.Split('-', '_')[0].ToLowerInvariant();

    public static CultureInfo FormattingCulture(string inUse, CultureInfo system)
    {
        if (Supported(system.Name) == inUse) return WithGregorianMonths(system);
        var subtags = system.Name.Split('-', '_');
        var region = subtags.Skip(1).FirstOrDefault(subtag => subtag.Length == 2 && subtag.All(char.IsAsciiLetter));
        var ownRegion = inUse.Split('-').Skip(1).Any(subtag => subtag.Length == 2);
        return WithGregorianMonths((region is null || ownRegion ? null : Culture($"{inUse}-{region.ToUpperInvariant()}")) ?? Culture(inUse) ?? system);
    }

    public static CultureInfo WithGregorianMonths(CultureInfo culture)
    {
        var sample = new DateTime(2026, 11, 30);
        var calendar = culture.DateTimeFormat.Calendar;
        if (calendar.GetMonth(sample) == sample.Month && calendar.GetDayOfMonth(sample) == sample.Day) return culture;
        if (culture.OptionalCalendars.OfType<GregorianCalendar>().FirstOrDefault() is not { } gregorian) return culture;
        var changed = (CultureInfo)culture.Clone();
        changed.DateTimeFormat.Calendar = gregorian;
        return CultureInfo.ReadOnly(changed);
    }

    public static bool? StartsRightToLeft(string text)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            if (Rune.IsLetter(rune)) return IsRightToLeftScript(rune.Value);
        }
        return null;
    }

    private static bool IsRightToLeftScript(int scalar) =>
        scalar is >= 0x0590 and <= 0x08FF or >= 0xFB1D and <= 0xFDFF or >= 0xFE70 and <= 0xFEFF
            or >= 0x10800 and <= 0x10FFF or >= 0x1E800 and <= 0x1EFFF;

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

public sealed class AppLanguageSettings
{
    public const string LanguagesKey = "AppleLanguages";
    public const string TextDirectionKey = "AppleTextDirection";

    private readonly ISettingsStore settings;
    private readonly ISystemLanguages system;

    public AppLanguageSettings(ISettingsStore settings, ISystemLanguages system)
    {
        this.settings = settings;
        this.system = system;
        InUse = AppLanguage.Shown(Chosen, SystemLanguages);
    }

    public string InUse { get; }

    public string Chosen =>
        (settings.GetStrings(LanguagesKey) ?? []).Select(AppLanguage.Supported).FirstOrDefault(code => code is not null) ?? "";

    public IReadOnlyList<string> SystemLanguages => system.PreferredLanguages;

    public bool SpeaksSystemLanguage => SystemLanguages.Count > 0 && AppLanguage.Supported(SystemLanguages[0]) is not null;

    public string Shown(string choice) => AppLanguage.Shown(choice, SystemLanguages);

    public string? SystemLanguageCode => SystemLanguages.Count > 0 ? AppLanguage.LanguageOf(SystemLanguages[0]) : null;

    public void Apply(string code)
    {
        LanguageOffer.MarkMade(settings);
        if (code.Length == 0)
        {
            settings.Remove(LanguagesKey);
            settings.Remove(TextDirectionKey);
        }
        else
        {
            settings.Set(LanguagesKey, [code]);
            settings.Set(TextDirectionKey, AppLanguage.IsRightToLeft(code));
        }
    }
}

public static class LanguageOffer
{
    public const string Key = "languageOffered";
    public const string OnboardingDoneKey = "onboardingDone";

    public static bool IsDue(ISettingsStore settings, string chosen) =>
        settings.GetBool(OnboardingDoneKey) && !settings.GetBool(Key) && chosen.Length == 0;

    public static void MarkMade(ISettingsStore settings) => settings.Set(Key, true);
}

public static class SummaryLanguage
{
    public const string Key = "summaryLanguage";
    public const string FollowsApp = "app";
    public const string MatchesCall = "call";

    public static string Chosen(ISettingsStore settings) => settings.GetString(Key) ?? FollowsApp;

    public static string Rule(string choice, AppLanguageSettings? language = null)
    {
        const string keepEnglish = "Keep the JSON keys, and the values of \"kind\", \"owner\", \"proposed_by\", \"agreed_by\", "
            + "\"weekday\" and \"due_weekday\", in English exactly as specified.";
        var appLanguageIsAFallback = language is null || (language.Chosen.Length == 0 && !language.SpeaksSystemLanguage);
        if (choice == MatchesCall || (choice == FollowsApp && appLanguageIsAFallback))
        {
            return "Write every text value in the language the transcript is mostly in. " + keepEnglish;
        }
        var code = choice == FollowsApp ? language!.InUse : choice;
        return $"Write every text value in {AppLanguage.EnglishName(code)}, whatever language the call is in. " + keepEnglish;
    }
}
