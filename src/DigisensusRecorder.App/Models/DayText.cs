using System.Globalization;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public static class DayText
{
    public static string Title(DateOnly day)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var culture = CultureInfo.CurrentCulture;
        var sameYear = day.Year == today.Year;
        var dayAndMonth = day.ToString(culture.DateTimeFormat.MonthDayPattern, culture) + (sameYear ? "" : day.ToString(" yyyy", culture));
        if (day == today) return L.T("Today, {0}", dayAndMonth);
        if (day == today.AddDays(-1)) return L.T("Yesterday, {0}", dayAndMonth);
        return day.ToString("dddd, ", culture) + dayAndMonth;
    }

    public static string Title(DateTimeOffset instant) => Title(Day(instant));

    public static string Short(DateTimeOffset instant)
    {
        var day = Day(instant);
        var today = DateOnly.FromDateTime(DateTime.Now);
        var time = DateText.ShortTime(instant);
        if (day == today) return L.T("Today, {0}", time);
        if (day == today.AddDays(-1)) return L.T("Yesterday, {0}", time);
        return day.ToString("d MMM", CultureInfo.CurrentCulture) + ", " + time;
    }

    public static string DayAndShortMonth(DateTimeOffset instant) => Day(instant).ToString("d MMM", CultureInfo.CurrentCulture);

    public static DateOnly Day(DateTimeOffset instant) => LocalCalendar.Current.Day(instant);
}
