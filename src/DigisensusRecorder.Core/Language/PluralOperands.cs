using System.Globalization;

namespace DigisensusRecorder.Core;

internal readonly record struct PluralOperands(long Integer, int FractionDigits, long Fraction, long FractionWithoutTrailingZeros)
{
    private const int LongestFraction = 18;

    public bool IsWhole => FractionWithoutTrailingZeros == 0;

    public bool HasNoFractionDigits => FractionDigits == 0;

    public bool Is(long number) => IsWhole && Integer == number;

    public bool WholeEndsWithin(int modulus, int first, int last) =>
        IsWhole && Integer % modulus >= first && Integer % modulus <= last;

    public static PluralOperands? Of(object? argument) => argument switch
    {
        sbyte or byte or short or ushort or int or uint or long => Whole(Convert.ToInt64(argument, CultureInfo.InvariantCulture)),
        ulong number => Whole((long)Math.Min(number, long.MaxValue)),
        float or double or decimal => Written(Convert.ToString(argument, CultureInfo.InvariantCulture) ?? ""),
        _ => null,
    };

    public static PluralOperands? FirstOf(object?[] arguments)
    {
        foreach (var argument in arguments)
        {
            if (Of(argument) is { } operands) return operands;
        }
        return null;
    }

    private static PluralOperands Whole(long number) => new(number == long.MinValue ? long.MaxValue : Math.Abs(number), 0, 0, 0);

    private static PluralOperands? Written(string number)
    {
        var digits = number.TrimStart('-');
        var point = digits.IndexOf('.');
        var whole = point < 0 ? digits : digits[..point];
        var fraction = point < 0 ? "" : digits[(point + 1)..];
        if (fraction.Length > LongestFraction || !Digits(whole, out var integer)) return null;
        if (!Digits(fraction, out var fractionValue) || !Digits(fraction.TrimEnd('0'), out var trimmed)) return null;
        return new PluralOperands(integer, fraction.Length, fractionValue, trimmed);
    }

    private static bool Digits(string text, out long value)
    {
        value = 0;
        return text.Length == 0 || long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }
}
