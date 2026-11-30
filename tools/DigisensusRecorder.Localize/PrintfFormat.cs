using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace DigisensusRecorder.Localize;

public enum ArgumentKind
{
    Text,
    Integer,
    Decimal,
}

public sealed record FormatArgument(int Index, ArgumentKind Kind);

public static partial class PrintfFormat
{
    private const int DefaultPrecision = 6;

    [GeneratedRegex(@"%(?:(?<position>[0-9]+)\$)?(?<flags>[-+0#]*)(?<width>[0-9]+)?(?:\.(?<precision>[0-9]+))?(?<length>hh|h|ll|l|q|L|z|t|j)?(?<conversion>[@%A-Za-z])")]
    private static partial Regex Specifier();

    public static bool HasArguments(string text) => Arguments(text).Count > 0;

    public static IReadOnlyList<FormatArgument> Arguments(string text)
    {
        var arguments = new List<FormatArgument>();
        Walk(text, (_, argument) => arguments.Add(argument), _ => { });
        return arguments;
    }

    public static string ToDotNet(string text) => ToDotNet(text, HasArguments(text));

    public static string ToDotNet(string text, bool isFormat)
    {
        if (!isFormat) return text;
        var converted = new StringBuilder();
        Walk(text, (specifier, argument) => converted.Append(Placeholder(specifier, argument, text)), literal => converted.Append(Literal(literal, text)));
        return converted.ToString();
    }

    private static void Walk(string text, Action<Match, FormatArgument> onArgument, Action<string> onLiteral)
    {
        var unnumbered = 0;
        var end = 0;
        foreach (Match specifier in Specifier().Matches(text))
        {
            onLiteral(text[end..specifier.Index]);
            end = specifier.Index + specifier.Length;
            if (specifier.Groups["conversion"].Value == "%")
            {
                if (specifier.Length != 2) throw Unsupported(specifier.Value, text);
                onLiteral("%%");
                continue;
            }
            var position = specifier.Groups["position"];
            var index = position.Success ? int.Parse(position.Value, CultureInfo.InvariantCulture) - 1 : unnumbered++;
            if (index < 0) throw Unsupported(specifier.Value, text);
            onArgument(specifier, new FormatArgument(index, Kind(specifier, text)));
        }
        onLiteral(text[end..]);
    }

    private static ArgumentKind Kind(Match specifier, string text) => specifier.Groups["conversion"].Value switch
    {
        "@" or "s" or "S" or "c" or "C" => ArgumentKind.Text,
        "d" or "D" or "i" or "u" or "U" or "x" or "X" => ArgumentKind.Integer,
        "f" or "F" => ArgumentKind.Decimal,
        _ => throw Unsupported(specifier.Value, text),
    };

    private static string Placeholder(Match specifier, FormatArgument argument, string text)
    {
        var flags = specifier.Groups["flags"].Value;
        var width = specifier.Groups["width"].Value;
        var precision = specifier.Groups["precision"];
        var conversion = specifier.Groups["conversion"].Value;
        if (flags is not ("" or "-" or "0")) throw Unsupported(specifier.Value, text);
        var isZeroPadded = flags == "0" && width.Length > 0;
        if (isZeroPadded && argument.Kind != ArgumentKind.Integer) throw Unsupported(specifier.Value, text);
        if (precision.Success && argument.Kind == ArgumentKind.Integer) throw Unsupported(specifier.Value, text);
        var alignment = width.Length == 0 || isZeroPadded ? "" : "," + flags + width;
        var format = argument.Kind switch
        {
            ArgumentKind.Decimal => ":F" + (precision.Success ? precision.Value : DefaultPrecision.ToString(CultureInfo.InvariantCulture)),
            ArgumentKind.Integer when conversion is "x" or "X" => ":" + conversion + (isZeroPadded ? width : ""),
            ArgumentKind.Integer when isZeroPadded => ":D" + width,
            _ => "",
        };
        return "{" + argument.Index.ToString(CultureInfo.InvariantCulture) + alignment + format + "}";
    }

    private static string Literal(string literal, string text)
    {
        if (literal == "%%") return "%";
        if (literal.Contains('%')) throw Unsupported("%", text);
        return literal.Replace("{", "{{").Replace("}", "}}");
    }

    private static FormatException Unsupported(string specifier, string text) =>
        new($"Unsupported format specifier \"{specifier}\" in \"{text}\"");
}
