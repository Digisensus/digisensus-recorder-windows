using System.Text;

namespace DigisensusRecorder.Core.Tests;

public class AgreementCalendarTests
{
    private readonly DateTimeOffset stamp = DateTimeOffset.FromUnixTimeSeconds(1_792_850_000);

    private readonly Agreement meeting = new()
    {
        RecordingId = 1, Title = "Call with Acme; pricing, v2", Kind = AgreementKind.Meeting,
        Day = "2026-10-28", Time = "17:30", DurationMinutes = 45,
    };

    private readonly Agreement deadline = new() { RecordingId = 1, Title = "Offer due", Kind = AgreementKind.Deadline, Day = "2026-10-31" };

    private static string Utc(DateTimeOffset date) => date.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'");

    [Fact]
    public void StartKeepsTheClockTimeOnADaylightSavingDay()
    {
        var call = new Agreement { RecordingId = 1, Title = "Call", Kind = AgreementKind.Meeting, Day = "2026-10-25", Time = "17:30" };
        var start = Assert.NotNull(call.Start);
        var clock = LocalCalendar.Current.WallClock(start);
        Assert.Equal([2026, 10, 25, 17, 30], [clock.Year, clock.Month, clock.Day, clock.Hour, clock.Minute]);
    }

    [Fact]
    public void AllDayEventsEndTheNextDay()
    {
        Assert.Equal(LocalCalendar.Current.AddingDays(Assert.NotNull(deadline.Start), 1), deadline.End);
        Assert.Equal(45 * 60, (Assert.NotNull(meeting.End) - Assert.NotNull(meeting.Start)).TotalSeconds);
    }

    [Fact]
    public void IcsFilesAreEscapedAndUseUTCForTimedEvents()
    {
        var ics = Assert.IsType<string>(meeting.IcsFile("Line one\nLine two", uid: "u1", now: stamp));
        Assert.True(ics.StartsWith("BEGIN:VCALENDAR\r\n") && ics.EndsWith("END:VCALENDAR\r\n"));
        Assert.Contains(@"SUMMARY:Call with Acme\; pricing\, v2" + "\r\n", ics);
        Assert.Contains(@"DESCRIPTION:Line one\nLine two" + "\r\n", ics);
        Assert.Contains($"DTSTART:{Utc(Assert.NotNull(meeting.Start))}\r\n", ics);
        Assert.True(ics.Contains("UID:u1@recorder.digisensus.com") && ics.Contains("TRIGGER:-PT15M"));
        Assert.Contains("DTSTAMP:20261024T135320Z\r\n", ics);
    }

    [Fact]
    public void IcsAllDayEventsSpanOneDate()
    {
        var ics = Assert.IsType<string>(deadline.IcsFile("", uid: "u2", now: stamp));
        Assert.True(ics.Contains("DTSTART;VALUE=DATE:20261031\r\n") && ics.Contains("DTEND;VALUE=DATE:20261101\r\n"));
        Assert.Contains("TRIGGER:PT540M", ics);
    }

    [Fact]
    public void IcsLinesAreFoldedWithinSeventyFiveBytes()
    {
        var notes = string.Concat(Enumerable.Repeat("Susitarėme dėl sąskaitos ", 12));
        var ics = Assert.IsType<string>(deadline.IcsFile(notes, uid: "u3", now: stamp));
        Assert.All(ics.Split("\r\n"), line => Assert.True(Encoding.UTF8.GetByteCount(line) <= 75));
        Assert.Contains("DESCRIPTION:" + notes + "\r\n", ics.Replace("\r\n ", ""));
    }

    [Fact]
    public void GoogleLinksCarryUTCTimesOrAllDayDates()
    {
        var link = Assert.IsType<string>(meeting.GoogleCalendarLink("a&b + c"));
        Assert.Equal("calendar.google.com", new Uri(link).Host);
        Assert.Contains("details=a%26b%20%2B%20c", link);
        Assert.Equal(Utc(Assert.NotNull(meeting.Start)) + "/" + Utc(Assert.NotNull(meeting.End)), LinkReading.Query(link, "dates"));
        Assert.Contains("dates=20261031/20261101", Assert.IsType<string>(deadline.GoogleCalendarLink("")));
    }

    [Fact]
    public void OutlookLinksUseTheGivenHost()
    {
        var link = Assert.IsType<string>(deadline.OutlookLink("outlook.office.com", ""));
        Assert.Equal("outlook.office.com", new Uri(link).Host);
        Assert.Equal("2026-10-31", LinkReading.Query(link, "startdt"));
        Assert.Equal("true", LinkReading.Query(link, "allday"));
    }

    [Fact]
    public void LinksAreEncodedTheWayTheMacAppEncodesThem()
    {
        var everything = string.Concat(Enumerable.Range(32, 95).Select(code => (char)code)) + "žą\n\t€😀";
        Assert.Equal(
            "https://h.example/p?v=%20!%22%23$%25%26'()*%2B,-./0123456789:;%3C%3D%3E?@ABCDEFGHIJKLMNOPQRSTUVWXYZ%5B%5C%5D%5E_%60abcdefghijklmnopqrstuvwxyz%7B%7C%7D~%C5%BE%C4%85%0A%09%E2%82%AC%F0%9F%98%80",
            Links.Link("h.example", "/p", [("v", everything)]));
        Assert.Equal(everything, LinkReading.Query(Links.Link("h.example", "/p", [("v", everything)]), "v"));
    }

    [Fact]
    public void TimedOutlookLinksAndTheCalendarFileGoThroughTheOpener()
    {
        var link = Assert.IsType<string>(meeting.OutlookLink("outlook.live.com", "notes"));
        Assert.Equal(Assert.NotNull(meeting.Start).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"), LinkReading.Query(link, "startdt"));
        Assert.Equal("false", LinkReading.Query(link, "allday"));

        var recording = new Recording { FileName = "rec.ogg", StartedAt = stamp, Format = "ogg", Title = "Pricing", SummaryShort = "They agreed." };
        var folder = Path.Combine(Path.GetTempPath(), $"dsrec-core-tests-{Guid.NewGuid()}");
        try
        {
            var opener = new RememberingOpener();
            var writer = new CalendarWriter(opener, folder);
            writer.Add(meeting with { Quote = "trečiadienį" }, recording, CalendarDestination.OtherApp);
            var file = Assert.Single(opener.Files);
            Assert.Equal("Call with Acme; pricing, v2.ics", Path.GetFileName(file));
            Assert.Contains(@"\n\n“trečiadienį”", File.ReadAllText(file).Replace("\r\n ", ""));
            writer.Add(meeting, recording, CalendarDestination.Google);
            writer.Add(meeting, recording, CalendarDestination.Microsoft365);
            Assert.Equal(["calendar.google.com", "outlook.office.com"], opener.Links.Select(opened => new Uri(opened).Host));
            var undated = Assert.Throws<CalendarWriteError>(() => writer.Add(meeting with { Day = "soon" }, recording, CalendarDestination.Google));
            Assert.Equal("This agreement has no valid date.", undated.Message);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
