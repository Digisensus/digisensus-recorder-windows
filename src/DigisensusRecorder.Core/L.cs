namespace DigisensusRecorder.Core;

public static class L
{
    private static volatile Translations active = Translations.For(Translations.English);

    public static string Language => active.Code;

    public static void Use(string language) =>
        active = Translations.For(AppLanguage.Supported(language) ?? Translations.English);

    public static void Use(AppLanguageSettings settings) => Use(settings.InUse);

    public static void UsePlatformStrings(Func<string, Stream?>? ofLanguage)
    {
        Translations.UsePlatformStrings(ofLanguage);
        active = Translations.For(active.Code);
    }

    public static string T(string english) => active.Text(english);

    public static string T(string english, params object?[] arguments) => active.Format(english, arguments);
}
