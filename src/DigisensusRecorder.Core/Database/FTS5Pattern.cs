namespace DigisensusRecorder.Core;

internal static class FTS5Pattern
{
    public static string? MatchingAllPrefixesIn(string text)
    {
        var tokens = AsciiTokens(text);
        return tokens.Count == 0 ? null : string.Join(" ", tokens.Select(token => token + "*"));
    }

    private static List<string> AsciiTokens(string text)
    {
        var tokens = new List<string>();
        var start = -1;
        for (var index = 0; index <= text.Length; index++)
        {
            var isTokenCharacter = index < text.Length && (text[index] >= 0x80 || char.IsAsciiLetterOrDigit(text[index]));
            if (isTokenCharacter && start < 0) start = index;
            if (!isTokenCharacter && start >= 0)
            {
                tokens.Add(string.Concat(text[start..index].Select(character => char.IsAsciiLetterUpper(character) ? char.ToLowerInvariant(character) : character)));
                start = -1;
            }
        }
        return tokens;
    }
}
