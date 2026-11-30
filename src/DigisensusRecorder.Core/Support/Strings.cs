using System.Globalization;

namespace DigisensusRecorder.Core;

internal static class Strings
{
    public static string TrimWhitespaces(this string text)
    {
        var start = 0;
        var end = text.Length;
        while (start < end && IsWhitespace(text[start])) start++;
        while (end > start && IsWhitespace(text[end - 1])) end--;
        return text[start..end];
    }

    public static string TrimCharacters(this string text, Func<char, bool> trimmed)
    {
        var start = 0;
        var end = text.Length;
        while (start < end && trimmed(text[start])) start++;
        while (end > start && trimmed(text[end - 1])) end--;
        return text[start..end];
    }

    public static bool IsWhitespace(char character) =>
        character == '\t' || char.GetUnicodeCategory(character) == UnicodeCategory.SpaceSeparator;

    public static string Prefix(this string text, int count)
    {
        if (text.Length <= count) return text;
        var elements = StringInfo.GetTextElementEnumerator(text);
        var taken = 0;
        while (elements.MoveNext())
        {
            if (taken == count) return text[..elements.ElementIndex];
            taken++;
        }
        return text;
    }

    public static int CharacterCount(this string text) => new StringInfo(text).LengthInTextElements;

    public static string Lowercased(this string text) => text.ToLowerInvariant();

    public static long? Integer(string text) =>
        long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) ? value : null;

    public static double? Number(string text) =>
        double.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
            CultureInfo.InvariantCulture, out var value) ? value : null;

    public static bool SameIgnoringCase(string first, string second) =>
        string.Compare(first, second, CultureInfo.InvariantCulture, CompareOptions.IgnoreCase) == 0;

    public static bool LocalizedStandardContains(this string text, string part) =>
        CultureInfo.CurrentCulture.CompareInfo.IndexOf(text, part, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    public static int LocalizedStandardCompare(string first, string second)
    {
        var order = string.Compare(first, second, CultureInfo.CurrentCulture, CompareOptions.NumericOrdering);
        return order != 0 ? order : string.CompareOrdinal(first, second);
    }

    public static string FixedTwoDecimals(double value)
    {
        var eighths = value * 8;
        var isExactTie = Math.Abs(eighths) < 1e15 && eighths == Math.Floor(eighths) && Math.Abs(eighths % 2) == 1;
        return isExactTie
            ? Math.Round((decimal)value, 2, MidpointRounding.ToEven).ToString("F2", CultureInfo.InvariantCulture)
            : value.ToString("F2", CultureInfo.InvariantCulture);
    }

    public static string SafeFileName(this string text)
    {
        var unsafeCharacters = Path.GetInvalidFileNameChars();
        var safe = string.Concat(text.Select(character =>
            character is '/' or ':' or '\\' || unsafeCharacters.Contains(character) ? '-' : character));
        return safe.Prefix(80);
    }
}
