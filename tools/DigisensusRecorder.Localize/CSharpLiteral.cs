using System.Globalization;
using System.Text;

namespace DigisensusRecorder.Localize;

public static class CSharpLiteral
{
    public static string? ReadArgument(string code, int start)
    {
        var text = new StringBuilder();
        var position = start;
        while (true)
        {
            position = SkipWhitespace(code, position);
            if (!TryRead(code, ref position, text)) return null;
            position = SkipWhitespace(code, position);
            if (position < code.Length && code[position] == '+')
            {
                position++;
                continue;
            }
            return position < code.Length && code[position] is ',' or ')' ? text.ToString() : null;
        }
    }

    private static int SkipWhitespace(string code, int position)
    {
        while (position < code.Length && char.IsWhiteSpace(code[position])) position++;
        return position;
    }

    private static bool TryRead(string code, ref int position, StringBuilder text)
    {
        if (code.AsSpan(position).StartsWith("\"\"\"")) return false;
        if (code.AsSpan(position).StartsWith("@\"")) return TryReadVerbatim(code, ref position, text);
        return position < code.Length && code[position] == '"' && TryReadRegular(code, ref position, text);
    }

    private static bool TryReadVerbatim(string code, ref int position, StringBuilder text)
    {
        position += 2;
        while (position < code.Length)
        {
            if (code[position] != '"')
            {
                text.Append(code[position++]);
            }
            else if (position + 1 < code.Length && code[position + 1] == '"')
            {
                text.Append('"');
                position += 2;
            }
            else
            {
                position++;
                return true;
            }
        }
        return false;
    }

    private static bool TryReadRegular(string code, ref int position, StringBuilder text)
    {
        position++;
        while (position < code.Length && code[position] != '\n')
        {
            var character = code[position++];
            if (character == '"') return true;
            if (character != '\\')
            {
                text.Append(character);
                continue;
            }
            if (position >= code.Length || !TryReadEscape(code, ref position, text)) return false;
        }
        return false;
    }

    private static bool TryReadEscape(string code, ref int position, StringBuilder text)
    {
        var escape = code[position++];
        switch (escape)
        {
            case 'u': return TryReadCodePoint(code, ref position, text, 4, 4);
            case 'U': return TryReadCodePoint(code, ref position, text, 8, 8);
            case 'x': return TryReadCodePoint(code, ref position, text, 1, 4);
        }
        var simple = escape switch
        {
            '\\' => '\\',
            '"' => '"',
            '\'' => '\'',
            '0' => '\0',
            'a' => '\a',
            'b' => '\b',
            'e' => '\u001B',
            'f' => '\f',
            'n' => '\n',
            'r' => '\r',
            't' => '\t',
            'v' => '\v',
            _ => (char?)null,
        };
        if (simple is null) return false;
        text.Append(simple.Value);
        return true;
    }

    private static bool TryReadCodePoint(string code, ref int position, StringBuilder text, int fewest, int most)
    {
        var length = 0;
        while (length < most && position + length < code.Length && char.IsAsciiHexDigit(code[position + length])) length++;
        if (length < fewest) return false;
        var value = int.Parse(code.AsSpan(position, length), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        if (value > 0x10FFFF || value is >= 0xD800 and <= 0xDFFF && most == 8) return false;
        text.Append(most == 8 ? char.ConvertFromUtf32(value) : ((char)value).ToString());
        position += length;
        return true;
    }
}
