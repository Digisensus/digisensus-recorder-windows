using System.Globalization;
using System.Text.RegularExpressions;

namespace DigisensusRecorder.Core;

internal static partial class DatabaseDate
{
    public static string Text(DateTimeOffset date) =>
        date.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);

    public static DateTimeOffset? Parse(object? value) => value switch
    {
        string text => ParseText(text),
        long seconds => DateTimeOffset.UnixEpoch.AddSeconds(seconds),
        double seconds => DateTimeOffset.UnixEpoch.AddSeconds(seconds),
        _ => null,
    };

    private static DateTimeOffset? ParseText(string text)
    {
        var match = StoredDate().Match(text);
        if (!match.Success) return null;
        int Part(int group) => match.Groups[group].Success ? int.Parse(match.Groups[group].ValueSpan, CultureInfo.InvariantCulture) : 0;
        var (year, month, day) = (Part(1), Part(2), Part(3));
        if (year < 1 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month)) return null;
        if (Part(4) > 23 || Part(5) > 59 || Part(6) > 59) return null;
        var offset = TimeSpan.Zero;
        if (match.Groups[8].Success && match.Groups[8].Value != "Z")
        {
            var zone = match.Groups[8].Value;
            offset = new TimeSpan(int.Parse(zone.AsSpan(1, 2), CultureInfo.InvariantCulture), int.Parse(zone.AsSpan(4, 2), CultureInfo.InvariantCulture), 0);
            if (offset > TimeSpan.FromHours(14)) return null;
            if (zone[0] == '-') offset = -offset;
        }
        var milliseconds = match.Groups[7].Success
            ? int.Parse(match.Groups[7].Value.PadRight(3, '0')[..3], CultureInfo.InvariantCulture)
            : 0;
        return new DateTimeOffset(year, month, day, Part(4), Part(5), Part(6), milliseconds, offset);
    }

    [GeneratedRegex(@"^(\d{4})-(\d{2})-(\d{2})(?:[ T](\d{2}):(\d{2})(?::(\d{2})(?:\.(\d+))?)?(Z|[+-]\d{2}:\d{2})?)?$", RegexOptions.CultureInvariant)]
    private static partial Regex StoredDate();
}
