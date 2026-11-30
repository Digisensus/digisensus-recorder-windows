namespace DigisensusRecorder.Core;

internal static class PluralRules
{
    public static Func<PluralOperands, PluralCategory> For(string language) => AppLanguage.LanguageOf(language) switch
    {
        "ar" => Arabic,
        "cs" => Czech,
        "da" => Danish,
        "de" or "en" or "nl" or "sv" => English,
        "es" => Spanish,
        "fr" or "pt" => French,
        "he" => Hebrew,
        "hi" => Hindi,
        "it" => Italian,
        "lt" => Lithuanian,
        "pl" => Polish,
        "ru" or "uk" => Russian,
        "tr" => Turkish,
        _ => Unchanging,
    };

    private static PluralCategory Unchanging(PluralOperands number) => PluralCategory.Other;

    private static PluralCategory English(PluralOperands number) =>
        number.Integer == 1 && number.HasNoFractionDigits ? PluralCategory.One : PluralCategory.Other;

    private static PluralCategory Turkish(PluralOperands number) => number.Is(1) ? PluralCategory.One : PluralCategory.Other;

    private static PluralCategory Hindi(PluralOperands number) =>
        number.Integer == 0 || number.Is(1) ? PluralCategory.One : PluralCategory.Other;

    private static PluralCategory Danish(PluralOperands number) =>
        number.Is(1) || (!number.IsWhole && number.Integer is 0 or 1) ? PluralCategory.One : PluralCategory.Other;

    private static PluralCategory Spanish(PluralOperands number) =>
        number.Is(1) ? PluralCategory.One : IsWholeMillions(number) ? PluralCategory.Many : PluralCategory.Other;

    private static PluralCategory French(PluralOperands number) =>
        number.Integer is 0 or 1 ? PluralCategory.One : IsWholeMillions(number) ? PluralCategory.Many : PluralCategory.Other;

    private static PluralCategory Italian(PluralOperands number) =>
        number.Integer == 1 && number.HasNoFractionDigits ? PluralCategory.One
        : IsWholeMillions(number) ? PluralCategory.Many : PluralCategory.Other;

    private static PluralCategory Hebrew(PluralOperands number)
    {
        if (number.Integer == 1 && number.HasNoFractionDigits) return PluralCategory.One;
        if (number.Integer == 0 && !number.HasNoFractionDigits) return PluralCategory.One;
        return number.Integer == 2 && number.HasNoFractionDigits ? PluralCategory.Two : PluralCategory.Other;
    }

    private static PluralCategory Arabic(PluralOperands number)
    {
        if (number.Is(0)) return PluralCategory.Zero;
        if (number.Is(1)) return PluralCategory.One;
        if (number.Is(2)) return PluralCategory.Two;
        if (number.WholeEndsWithin(100, 3, 10)) return PluralCategory.Few;
        return number.WholeEndsWithin(100, 11, 99) ? PluralCategory.Many : PluralCategory.Other;
    }

    private static PluralCategory Czech(PluralOperands number)
    {
        if (!number.HasNoFractionDigits) return PluralCategory.Many;
        if (number.Integer == 1) return PluralCategory.One;
        return number.Integer is >= 2 and <= 4 ? PluralCategory.Few : PluralCategory.Other;
    }

    private static PluralCategory Lithuanian(PluralOperands number)
    {
        var isTeen = number.WholeEndsWithin(100, 11, 19);
        if (number.WholeEndsWithin(10, 1, 1) && !isTeen) return PluralCategory.One;
        if (number.WholeEndsWithin(10, 2, 9) && !isTeen) return PluralCategory.Few;
        return number.Fraction != 0 ? PluralCategory.Many : PluralCategory.Other;
    }

    private static PluralCategory Polish(PluralOperands number)
    {
        if (!number.HasNoFractionDigits) return PluralCategory.Other;
        if (number.Integer == 1) return PluralCategory.One;
        var lastDigit = number.Integer % 10;
        var isTeen = number.Integer % 100 is >= 12 and <= 14;
        return lastDigit is >= 2 and <= 4 && !isTeen ? PluralCategory.Few : PluralCategory.Many;
    }

    private static PluralCategory Russian(PluralOperands number)
    {
        if (!number.HasNoFractionDigits) return PluralCategory.Other;
        var lastDigit = number.Integer % 10;
        var lastTwoDigits = number.Integer % 100;
        if (lastDigit == 1 && lastTwoDigits != 11) return PluralCategory.One;
        return lastDigit is >= 2 and <= 4 && lastTwoDigits is < 12 or > 14 ? PluralCategory.Few : PluralCategory.Many;
    }

    private static bool IsWholeMillions(PluralOperands number) =>
        number.Integer != 0 && number.Integer % 1_000_000 == 0 && number.HasNoFractionDigits;
}
