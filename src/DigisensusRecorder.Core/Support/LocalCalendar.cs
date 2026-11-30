namespace DigisensusRecorder.Core;

public sealed class LocalCalendar(TimeZoneInfo timeZone)
{
    public static LocalCalendar Current => new(TimeZoneInfo.Local);

    public TimeZoneInfo TimeZone { get; } = timeZone;

    public DateTime WallClock(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, TimeZone).DateTime;

    public DateTimeOffset Instant(DateTime wallClock)
    {
        var local = DateTime.SpecifyKind(wallClock, DateTimeKind.Unspecified);
        if (TimeZone.IsInvalidTime(local))
        {
            return new DateTimeOffset(local, TimeZone.GetUtcOffset(local.AddDays(-1))).ToOffset(TimeZone.GetUtcOffset(local.AddDays(1)));
        }
        var offset = TimeZone.IsAmbiguousTime(local) ? TimeZone.GetAmbiguousTimeOffsets(local).Max() : TimeZone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset);
    }

    public DateTimeOffset? Date(long year, long month, long day)
    {
        if (year is < 1 or > 9999 || month is < 1 or > 12) return null;
        if (day < 1 || day > DateTime.DaysInMonth((int)year, (int)month)) return null;
        return Instant(new DateTime((int)year, (int)month, (int)day));
    }

    public DateTimeOffset StartOfDay(DateTimeOffset instant) => Instant(WallClock(instant).Date);

    public DateTimeOffset AddingDays(DateTimeOffset instant, int days) => Instant(WallClock(instant).AddDays(days));

    public DateOnly Day(DateTimeOffset instant) => DateOnly.FromDateTime(WallClock(instant));

    public bool IsSameDay(DateTimeOffset first, DateTimeOffset second) => Day(first) == Day(second);
}
