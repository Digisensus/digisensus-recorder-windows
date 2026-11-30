using System.Collections;
using System.Globalization;
using System.Text;

namespace DigisensusRecorder.Core;

internal static class JsonText
{
    public static string Pretty(object? value)
    {
        var text = new StringBuilder();
        Write(text, value, indent: 0, escapeSlashes: false);
        return text.ToString();
    }

    public static string Compact(object? value)
    {
        var text = new StringBuilder();
        Write(text, value, indent: null, escapeSlashes: true);
        return text.ToString();
    }

    public static Dictionary<string, object?> WithoutNulls(params (string Key, object? Value)[] members) =>
        members.Where(member => member.Value is not null).ToDictionary(member => member.Key, member => member.Value);

    private static void Write(StringBuilder text, object? value, int? indent, bool escapeSlashes)
    {
        switch (value)
        {
            case null:
                text.Append("null");
                break;
            case string characters:
                WriteString(text, characters, escapeSlashes);
                break;
            case bool flag:
                text.Append(flag ? "true" : "false");
                break;
            case double number:
                text.Append(double.IsFinite(number) ? number.ToString("R", CultureInfo.InvariantCulture) : "null");
                break;
            case int or long:
                text.Append(Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture));
                break;
            case IEnumerable<KeyValuePair<string, object?>> members:
                var sorted = members.OrderBy(member => member.Key, StringComparer.Ordinal).ToList();
                WriteContainer(text, '{', '}', sorted.Count, indent, index =>
                {
                    WriteString(text, sorted[index].Key, escapeSlashes);
                    text.Append(indent is null ? ":" : " : ");
                    Write(text, sorted[index].Value, indent + 2, escapeSlashes);
                });
                break;
            case IEnumerable items:
                var list = items.Cast<object?>().ToList();
                WriteContainer(text, '[', ']', list.Count, indent, index => Write(text, list[index], indent + 2, escapeSlashes));
                break;
            default:
                throw new ArgumentException($"{value.GetType().Name} cannot be written as JSON");
        }
    }

    private static void WriteContainer(StringBuilder text, char open, char close, int count, int? indent, Action<int> writeItem)
    {
        text.Append(open);
        for (var index = 0; index < count; index++)
        {
            if (index > 0) text.Append(',');
            if (indent is { } depth) text.Append('\n').Append(' ', depth + 2);
            writeItem(index);
        }
        if (indent is { } closing)
        {
            text.Append('\n');
            if (count == 0) text.Append('\n');
            text.Append(' ', closing);
        }
        text.Append(close);
    }

    private static void WriteString(StringBuilder text, string value, bool escapeSlashes)
    {
        text.Append('"');
        foreach (var character in value)
        {
            switch (character)
            {
                case '"': text.Append("\\\""); break;
                case '\\': text.Append("\\\\"); break;
                case '/' when escapeSlashes: text.Append("\\/"); break;
                case '\b': text.Append("\\b"); break;
                case '\f': text.Append("\\f"); break;
                case '\n': text.Append("\\n"); break;
                case '\r': text.Append("\\r"); break;
                case '\t': text.Append("\\t"); break;
                case < ' ': text.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture)); break;
                default: text.Append(character); break;
            }
        }
        text.Append('"');
    }
}
