using System.Text;

namespace DigisensusRecorder.Core;

public static class Links
{
    private const string AllowedInQuery = "-._~!$'()*,:;?@/";

    public static string Link(string host, string path, IEnumerable<(string Name, string Value)> query, string scheme = "https") =>
        $"{scheme}://{host}{path}?" + string.Join("&", query.Select(item => $"{Encoded(item.Name)}={Encoded(item.Value)}"));

    public static string Decoded(string queryValue) => Uri.UnescapeDataString(queryValue);

    private static string Encoded(string text)
    {
        var encoded = new StringBuilder();
        foreach (var unit in Encoding.UTF8.GetBytes(text))
        {
            var character = (char)unit;
            if (char.IsAsciiLetterOrDigit(character) || AllowedInQuery.Contains(character)) encoded.Append(character);
            else encoded.Append('%').Append(unit.ToString("X2", System.Globalization.CultureInfo.InvariantCulture));
        }
        return encoded.ToString();
    }
}
