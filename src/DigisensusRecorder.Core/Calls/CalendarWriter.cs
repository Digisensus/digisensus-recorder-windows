using System.Globalization;
using System.Text;

namespace DigisensusRecorder.Core;

public enum CalendarDestination
{
    ThisMac,
    Google,
    Outlook,
    Microsoft365,
    OtherApp,
}

public static class CalendarDestinationExtensions
{
    public const string StorageKey = "calendarDestination";

    public static IReadOnlyList<CalendarDestination> AllCases { get; } =
    [
        CalendarDestination.ThisMac, CalendarDestination.Google, CalendarDestination.Outlook,
        CalendarDestination.Microsoft365, CalendarDestination.OtherApp,
    ];

    public static string RawValue(this CalendarDestination destination) => destination switch
    {
        CalendarDestination.ThisMac => "thisMac",
        CalendarDestination.Google => "google",
        CalendarDestination.Outlook => "outlook",
        CalendarDestination.Microsoft365 => "microsoft365",
        _ => "otherApp",
    };

    public static CalendarDestination? FromRawValue(string? rawValue) =>
        AllCases.Cast<CalendarDestination?>().FirstOrDefault(destination => destination!.Value.RawValue() == rawValue);

    public static string Title(this CalendarDestination destination) => destination switch
    {
        CalendarDestination.ThisMac => L.T("Calendar on this Mac"),
        CalendarDestination.Google => L.T("Google Calendar"),
        CalendarDestination.Outlook => L.T("Outlook.com"),
        CalendarDestination.Microsoft365 => L.T("Outlook (Microsoft 365)"),
        _ => L.T("Another app (.ics file)"),
    };

    public static string Explanation(this CalendarDestination destination) => destination switch
    {
        CalendarDestination.ThisMac => L.T("Goes to the default calendar in Calendar, including Google or Exchange accounts added in System Settings › Internet Accounts."),
        CalendarDestination.OtherApp => L.T("Opens the event in the app your Mac uses for calendar files."),
        _ => L.T("Opens the event in your browser to check and save."),
    };
}

public sealed class CalendarWriteError : Exception
{
    public enum Kind
    {
        NoDate,
        NoDefaultCalendar,
    }

    private CalendarWriteError(Kind reason, string message) : base(message) => Reason = reason;

    public Kind Reason { get; }

    public static CalendarWriteError NoDate() => new(Kind.NoDate, L.T("This agreement has no valid date."));

    public static CalendarWriteError NoDefaultCalendar() => new(Kind.NoDefaultCalendar,
        L.T("Calendar has no default calendar for new events. Choose one in Calendar › Settings › General."));
}

public sealed class CalendarWriter(ILinkOpener opener, string? temporaryFolder = null)
{
    public const string EventsFolderName = "Calendar events";

    public void Add(Agreement agreement, Recording recording, CalendarDestination destination)
    {
        var notes = agreement.Notes(recording);
        switch (destination)
        {
            case CalendarDestination.ThisMac or CalendarDestination.OtherApp:
                OpenFile(agreement, notes);
                break;
            case CalendarDestination.Google:
                Open(agreement.GoogleCalendarLink(notes));
                break;
            case CalendarDestination.Outlook:
                Open(agreement.OutlookLink("outlook.live.com", notes));
                break;
            default:
                Open(agreement.OutlookLink("outlook.office.com", notes));
                break;
        }
    }

    private void OpenFile(Agreement agreement, string notes)
    {
        var ics = agreement.IcsFile(notes) ?? throw CalendarWriteError.NoDate();
        var folder = Path.Combine(temporaryFolder ?? Path.GetTempPath(), EventsFolderName);
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, agreement.Title.SafeFileName() + ".ics");
        File.WriteAllText(file, ics, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        opener.OpenFile(file);
    }

    private void Open(string? link) => opener.Open(link ?? throw CalendarWriteError.NoDate());
}

public static class AgreementCalendar
{
    public static TimeSpan AlarmOffset(this Agreement agreement) =>
        agreement.IsAllDay ? TimeSpan.FromHours(9) : TimeSpan.FromMinutes(-15);

    public static string Notes(this Agreement agreement, Recording recording)
    {
        var lines = new List<string> { recording.Origin };
        if (recording.SummaryShort is { } headline) lines.Add(headline);
        if (agreement.Quote is { } quote) lines.AddRange(["", $"“{quote}”"]);
        return string.Join("\n", lines);
    }

    public static string? GoogleCalendarLink(this Agreement agreement, string notes)
    {
        if (agreement.Start is not { } start || agreement.End is not { } end) return null;
        var dates = agreement.IsAllDay
            ? new[] { CompactDay(start), CompactDay(end) }
            : new[] { DateText.CompactUTC(start), DateText.CompactUTC(end) };
        return Links.Link("calendar.google.com", "/calendar/render",
        [
            ("action", "TEMPLATE"), ("text", agreement.Title), ("dates", string.Join("/", dates)), ("details", notes),
        ]);
    }

    public static string? OutlookLink(this Agreement agreement, string host, string notes)
    {
        if (agreement.Start is not { } start || agreement.End is not { } end) return null;
        Func<DateTimeOffset, string> format = agreement.IsAllDay ? Agreement.DayOf : DateText.InternetUTC;
        return Links.Link(host, "/calendar/0/deeplink/compose",
        [
            ("path", "/calendar/action/compose"), ("rru", "addevent"), ("subject", agreement.Title), ("body", notes),
            ("startdt", format(start)), ("enddt", format(end)), ("allday", agreement.IsAllDay ? "true" : "false"),
        ]);
    }

    public static string? IcsFile(this Agreement agreement, string notes, string? uid = null, DateTimeOffset? now = null)
    {
        if (agreement.Start is not { } start || agreement.End is not { } end) return null;
        string[] times = agreement.IsAllDay
            ? [$"DTSTART;VALUE=DATE:{CompactDay(start)}", $"DTEND;VALUE=DATE:{CompactDay(end)}"]
            : [$"DTSTART:{DateText.CompactUTC(start)}", $"DTEND:{DateText.CompactUTC(end)}"];
        var alarm = agreement.AlarmOffset();
        var alarmMinutes = ((long)Math.Abs(alarm.TotalSeconds) / 60).ToString(CultureInfo.InvariantCulture);
        string[] lines =
        [
            "BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//Digisensus//Digisensus Recorder//EN", "CALSCALE:GREGORIAN",
            "BEGIN:VEVENT", $"UID:{uid ?? Guid.NewGuid().ToString().ToUpperInvariant()}@recorder.digisensus.com",
            $"DTSTAMP:{DateText.CompactUTC(now ?? DateTimeOffset.UtcNow)}",
            .. times,
            $"SUMMARY:{IcsEscaped(agreement.Title)}", $"DESCRIPTION:{IcsEscaped(notes)}",
            "BEGIN:VALARM", "ACTION:DISPLAY", $"DESCRIPTION:{IcsEscaped(agreement.Title)}",
            $"TRIGGER:{(alarm < TimeSpan.Zero ? "-" : "")}PT{alarmMinutes}M", "END:VALARM",
            "END:VEVENT", "END:VCALENDAR",
        ];
        return string.Join("\r\n", lines.Select(IcsFolded)) + "\r\n";
    }

    private static string CompactDay(DateTimeOffset date) => Agreement.DayOf(date).Replace("-", "");

    private static string IcsEscaped(string text) =>
        text.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\r\n", "\\n").Replace("\n", "\\n");

    private static string IcsFolded(string line)
    {
        var parts = new List<string>();
        var current = new StringBuilder();
        var currentBytes = 0;
        var characters = StringInfo.GetTextElementEnumerator(line);
        while (characters.MoveNext())
        {
            var character = characters.GetTextElement();
            var bytes = Encoding.UTF8.GetByteCount(character);
            var limit = parts.Count == 0 ? 75 : 74;
            if (currentBytes + bytes > limit)
            {
                parts.Add(current.ToString());
                current.Clear();
                currentBytes = 0;
            }
            current.Append(character);
            currentBytes += bytes;
        }
        parts.Add(current.ToString());
        return string.Join("\r\n ", parts);
    }
}
