using System.Globalization;
using System.Text.RegularExpressions;

namespace DigisensusRecorder.Core;

public static partial class DateText
{
    public static string LongDateShortTime(DateTimeOffset instant, LocalCalendar? calendar = null, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        var local = (calendar ?? LocalCalendar.Current).WallClock(instant);
        var datePattern = Weekday().Replace(culture.DateTimeFormat.LongDatePattern, "").Trim();
        var date = local.ToString(datePattern, culture);
        var time = local.ToString("t", culture);
        return culture.TwoLetterISOLanguageName == "en" ? $"{date} at {time}" : $"{date} {time}";
    }

    public static string ShortTime(DateTimeOffset instant, LocalCalendar? calendar = null) =>
        (calendar ?? LocalCalendar.Current).WallClock(instant).ToString("t", CultureInfo.CurrentCulture);

    public static string InternetUTC(DateTimeOffset instant) =>
        instant.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    public static string CompactUTC(DateTimeOffset instant) =>
        instant.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

    public static DateTimeOffset? ParseInternet(string text)
    {
        var match = InternetDateTime().Match(text);
        if (!match.Success) return null;
        int Part(int group) => int.Parse(match.Groups[group].ValueSpan, CultureInfo.InvariantCulture);
        if (Part(2) is < 1 or > 12 || Part(3) < 1 || Part(3) > DateTime.DaysInMonth(Math.Max(Part(1), 1), Part(2))) return null;
        if (Part(1) < 1 || Part(4) > 23 || Part(5) > 59 || Part(6) > 59) return null;
        var offset = TimeSpan.Zero;
        var zone = match.Groups[8].Value;
        if (zone is not ("Z" or "z"))
        {
            var digits = zone[1..].Replace(":", "");
            offset = new TimeSpan(int.Parse(digits[..2], CultureInfo.InvariantCulture), int.Parse(digits[2..], CultureInfo.InvariantCulture), 0);
            if (offset > TimeSpan.FromHours(14)) return null;
            if (zone[0] == '-') offset = -offset;
        }
        var moment = new DateTimeOffset(Part(1), Part(2), Part(3), Part(4), Part(5), Part(6), offset);
        var fraction = match.Groups[7].Success ? double.Parse("0" + match.Groups[7].Value, CultureInfo.InvariantCulture) : 0;
        return moment.AddTicks((long)(fraction * TimeSpan.TicksPerSecond));
    }

    [GeneratedRegex(@"(^dddd[,\s]*)|([,\s]*dddd)")]
    private static partial Regex Weekday();

    [GeneratedRegex(@"^(\d{4})-(\d{2})-(\d{2})[Tt](\d{2}):(\d{2}):(\d{2})(\.\d+)?([Zz]|[+-]\d{2}:?\d{2})$", RegexOptions.CultureInvariant)]
    private static partial Regex InternetDateTime();
}
