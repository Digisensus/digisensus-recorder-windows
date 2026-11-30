using System.Globalization;

namespace DigisensusRecorder.Core;

public enum AgreementKind
{
    Meeting,
    Deadline,
    Reminder,
}

public enum AgreementStatus
{
    Suggested,
    Added,
    Dismissed,
}

public static class AgreementRawValues
{
    public static string RawValue(this AgreementKind kind) => kind switch
    {
        AgreementKind.Meeting => "meeting",
        AgreementKind.Deadline => "deadline",
        _ => "reminder",
    };

    public static AgreementKind? KindFromRawValue(string? rawValue) => rawValue switch
    {
        "meeting" => AgreementKind.Meeting,
        "deadline" => AgreementKind.Deadline,
        "reminder" => AgreementKind.Reminder,
        _ => null,
    };

    public static string RawValue(this AgreementStatus status) => status switch
    {
        AgreementStatus.Added => "added",
        AgreementStatus.Dismissed => "dismissed",
        _ => "suggested",
    };

    public static AgreementStatus? StatusFromRawValue(string? rawValue) => rawValue switch
    {
        "suggested" => AgreementStatus.Suggested,
        "added" => AgreementStatus.Added,
        "dismissed" => AgreementStatus.Dismissed,
        _ => null,
    };
}

public sealed record Agreement
{
    public const string DatabaseTableName = "agreement";
    public const int DefaultMinutes = 30;

    private static readonly string[] Weekdays = ["monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"];

    public long? Id { get; init; }
    public required long RecordingId { get; init; }
    public required string Title { get; init; }
    public required AgreementKind Kind { get; init; }
    public Owner? Owner { get; init; }
    public required string Day { get; init; }
    public string? Time { get; init; }
    public int? DurationMinutes { get; init; }
    public string? Quote { get; init; }
    public double? AtSeconds { get; init; }
    public AgreementStatus Status { get; init; } = AgreementStatus.Suggested;

    public bool IsAllDay => Time is null;

    public string DuplicateKey => Day + "|" + Title.Lowercased();

    public IReadOnlyDictionary<string, object?> JsonObject => JsonText.WithoutNulls(
        ("title", Title), ("kind", Kind.RawValue()), ("owner", Owner?.RawValue()), ("date", Day), ("time", Time),
        ("duration_minutes", DurationMinutes), ("quote", Quote), ("at", AtSeconds),
        ("added_to_calendar", Status == AgreementStatus.Added));

    public DateTimeOffset? Start
    {
        get
        {
            if (Date(Day) is not { } date) return null;
            if (Time is null || MinutesIntoDay(Time) is not { } minutes) return date;
            var calendar = LocalCalendar.Current;
            return calendar.Instant(calendar.WallClock(date).Date.AddMinutes(minutes));
        }
    }

    public DateTimeOffset? End
    {
        get
        {
            if (Start is not { } start) return null;
            return IsAllDay
                ? LocalCalendar.Current.AddingDays(start, 1)
                : start.AddSeconds((double)(DurationMinutes ?? DefaultMinutes) * 60);
        }
    }

    public static DateTimeOffset? Date(string day)
    {
        var parts = day.Split('-', StringSplitOptions.RemoveEmptyEntries).Select(Strings.Integer).ToList();
        if (parts is not [{ } year, { } month, { } dayOfMonth]) return null;
        return LocalCalendar.Current.Date(year, month, dayOfMonth);
    }

    public static int? MinutesIntoDay(string time)
    {
        var parts = time.TrimWhitespaces().Split(':', StringSplitOptions.RemoveEmptyEntries).Select(Strings.Integer).ToList();
        if (parts is not [{ } hour, { } minute] || hour is < 0 or >= 24 || minute is < 0 or >= 60) return null;
        return (int)(hour * 60 + minute);
    }

    public static string DayOf(DateTimeOffset date) =>
        LocalCalendar.Current.WallClock(date).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static string TimeOf(DateTimeOffset date) =>
        LocalCalendar.Current.WallClock(date).ToString("HH:mm", CultureInfo.InvariantCulture);

    public static string TimeOf(int minutesIntoDay) =>
        string.Create(CultureInfo.InvariantCulture, $"{minutesIntoDay / 60:00}:{minutesIntoDay % 60:00}");

    public static DateTimeOffset Moving(DateTimeOffset date, string toWeekday)
    {
        var wanted = Array.IndexOf(Weekdays, toWeekday.TrimWhitespaces().Lowercased());
        if (wanted < 0) return date;
        var calendar = LocalCalendar.Current;
        var current = ((int)calendar.WallClock(date).DayOfWeek + 6) % 7;
        return calendar.AddingDays(date, wanted - current);
    }
}
