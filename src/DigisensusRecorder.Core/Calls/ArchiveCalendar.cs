using System.Globalization;

namespace DigisensusRecorder.Core;

public static class ArchiveCalendar
{
    public sealed record Cell(DateOnly Date, bool InMonth);

    public static DateOnly StartOfMonth(DateOnly day) => new(day.Year, day.Month, 1);

    public static DateOnly ShiftingMonth(DateOnly month, int by) => StartOfMonth(month).AddMonths(by);

    public static IReadOnlyDictionary<DateOnly, int> Counts(IEnumerable<Recording> recordings, LocalCalendar? calendar = null)
    {
        var local = calendar ?? LocalCalendar.Current;
        return recordings.GroupBy(recording => local.Day(recording.StartedAt)).ToDictionary(group => group.Key, group => group.Count());
    }

    public static IReadOnlyList<Cell> Cells(DateOnly month, DayOfWeek? firstWeekday = null)
    {
        var first = StartOfMonth(month);
        var days = DateTime.DaysInMonth(first.Year, first.Month);
        var firstDay = firstWeekday ?? CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
        var leading = ((int)first.DayOfWeek - (int)firstDay + 7) % 7;
        var total = (int)Math.Ceiling((leading + days) / 7.0) * 7;
        return [.. Enumerable.Range(0, total).Select(index =>
            new Cell(first.AddDays(index - leading), index >= leading && index < leading + days))];
    }

    public static IReadOnlyList<string> WeekdaySymbols(CultureInfo? culture = null)
    {
        var chosen = culture ?? CultureInfo.CurrentCulture;
        var symbols = AppLanguage.Supported(chosen.Name) is { } language && FromSunday.TryGetValue(language, out var known)
            ? known
            : Shortened(chosen.DateTimeFormat);
        var first = (int)chosen.DateTimeFormat.FirstDayOfWeek;
        return [.. Enumerable.Range(0, 7).Select(index => symbols[(index + first) % 7])];
    }

    private static string[] Shortened(DateTimeFormatInfo format)
    {
        var symbols = format.AbbreviatedDayNames.Select(name => name.Prefix(2)).ToArray();
        return symbols.Distinct().Count() < symbols.Length ? format.ShortestDayNames : symbols;
    }

    private static readonly Dictionary<string, string[]> FromSunday = new()
    {
        ["ar"] = ["ح", "ن", "ث", "ر", "خ", "ج", "س"],
        ["cs"] = ["ne", "po", "út", "st", "čt", "pá", "so"],
        ["da"] = ["sø", "ma", "ti", "on", "to", "fr", "lø"],
        ["de"] = ["So", "Mo", "Di", "Mi", "Do", "Fr", "Sa"],
        ["en"] = ["Su", "Mo", "Tu", "We", "Th", "Fr", "Sa"],
        ["es"] = ["D", "L", "M", "X", "J", "V", "S"],
        ["fr"] = ["di", "lu", "ma", "me", "je", "ve", "sa"],
        ["he"] = ["א׳", "ב׳", "ג׳", "ד׳", "ה׳", "ו׳", "ש׳"],
        ["hi"] = ["र", "सो", "मं", "बु", "गु", "शु", "श"],
        ["id"] = ["Min", "Sen", "Sel", "Rab", "Kam", "Jum", "Sab"],
        ["it"] = ["do", "lu", "ma", "me", "gi", "ve", "sa"],
        ["ja"] = ["日", "月", "火", "水", "木", "金", "土"],
        ["ko"] = ["일", "월", "화", "수", "목", "금", "토"],
        ["lt"] = ["sk", "pr", "an", "tr", "kt", "pn", "št"],
        ["nl"] = ["zo", "ma", "di", "wo", "do", "vr", "za"],
        ["pl"] = ["ni", "po", "wt", "śr", "cz", "pt", "so"],
        ["pt-BR"] = ["dom", "seg", "ter", "qua", "qui", "sex", "sáb"],
        ["ru"] = ["Вс", "Пн", "Вт", "Ср", "Чт", "Пт", "Сб"],
        ["sv"] = ["sö", "må", "ti", "on", "to", "fr", "lö"],
        ["th"] = ["อา", "จ", "อ", "พ", "พฤ", "ศ", "ส"],
        ["tr"] = ["Pa", "Pz", "Sa", "Ça", "Pe", "Cu", "Cm"],
        ["uk"] = ["нд", "пн", "вт", "ср", "чт", "пт", "сб"],
        ["vi"] = ["CN", "T2", "T3", "T4", "T5", "T6", "T7"],
        ["zh-Hans"] = ["日", "一", "二", "三", "四", "五", "六"],
        ["zh-Hant"] = ["日", "一", "二", "三", "四", "五", "六"],
    };

    public static string CallsLabel(int count) => count == 0 ? L.T("no calls") : L.T("{0} calls", count);
}
