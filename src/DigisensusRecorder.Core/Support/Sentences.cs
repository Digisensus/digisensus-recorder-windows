using System.Globalization;

namespace DigisensusRecorder.Core;

internal static class Sentences
{
    private const string FullStops = ".\u2024\uFE52\uFF0E";
    private const string OtherTerminators = "!?\u203C\u203D\u2047\u2048\u2049\u3002\uFE56\uFE57\uFF01\uFF1F\uFF61\u0589\u061F\u06D4\u0964\u0965";
    private const string Continuations = ",-:;\u2013\u2014\uFE10\uFE13\uFE50\uFE55\uFF0C\uFF0D\uFF1A\uFF1B";
    private const string ParagraphSeparators = "\n\r\u0085\u2028\u2029";

    public static string First(string text)
    {
        for (var index = 0; index < text.Length; index++)
        {
            if (ParagraphSeparators.Contains(text[index])) return text[..(index + 1)];
            if (!IsTerminator(text[index])) continue;

            var end = index + 1;
            while (end < text.Length && IsTerminator(text[end])) end++;
            var endsWithFullStop = FullStops.Contains(text[end - 1]);
            var afterTerminators = end;
            while (end < text.Length && IsClose(text[end])) end++;
            var next = end;
            while (next < text.Length && IsSpace(text[next])) next++;

            if (next == text.Length) return text;
            if (ParagraphSeparators.Contains(text[next])) return text[..(next + 1)];
            if (Continuations.Contains(text[next]) || IsTerminator(text[next])) continue;
            if (endsWithFullStop && next == afterTerminators && char.IsDigit(text[next])) continue;
            if (endsWithFullStop && next == afterTerminators && char.IsUpper(text[next])
                && afterTerminators == index + 1 && index > 0 && char.IsLetter(text[index - 1]))
            {
                index = end - 1;
                continue;
            }
            if (endsWithFullStop && ContinuesInLowercase(text, next))
            {
                index = end - 1;
                continue;
            }
            return text[..next];
        }
        return text;
    }

    private static bool ContinuesInLowercase(string text, int from)
    {
        for (var index = from; index < text.Length; index++)
        {
            var character = text[index];
            if (char.IsLower(character)) return true;
            if (char.IsLetter(character) || ParagraphSeparators.Contains(character) || IsTerminator(character)) return false;
        }
        return false;
    }

    private static bool IsTerminator(char character) => FullStops.Contains(character) || OtherTerminators.Contains(character);

    private static bool IsSpace(char character) => char.IsWhiteSpace(character) && !ParagraphSeparators.Contains(character);

    private static bool IsClose(char character) => char.GetUnicodeCategory(character) is
        UnicodeCategory.OpenPunctuation or UnicodeCategory.ClosePunctuation
        or UnicodeCategory.InitialQuotePunctuation or UnicodeCategory.FinalQuotePunctuation
        || character is '"' or '\'';
}
