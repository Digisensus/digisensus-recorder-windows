using System.Globalization;

namespace DigisensusRecorder.Core.Tests;

public class LibraryQueriesTests
{
    private static readonly LocalCalendar Vilnius = new(TimeZoneInfo.FindSystemTimeZoneById("Europe/Vilnius"));

    private static Recording Call(long id, string day, string? source = null, params string[] tags) => new()
    {
        Id = id, FileName = $"rec-{id}.ogg", StartedAt = Vilnius.Instant(DateTime.Parse(day + "T23:30:00", CultureInfo.InvariantCulture)),
        Format = "ogg", SourceLabel = source, Tags = tags.ToValueList(),
    };

    private readonly Recording[] calls =
    [
        Call(4, "2026-11-28", "Zoom", "Work", "Clients"),
        Call(3, "2026-11-27", null, "Work"),
        Call(2, "2026-11-27", "Phone", "Personal"),
        Call(1, "2026-10-31", "Zoom"),
    ];

    [Fact]
    public void ListsAreFilteredBySourceTagAndDay()
    {
        var none = new HashSet<string>();
        Assert.Equal([4, 1], LibraryQueries.Filtered(calls, new HashSet<string> { "Zoom" }, none).Select(call => call.RowID));
        Assert.Equal([3], LibraryQueries.Filtered(calls, new HashSet<string> { "Manual", "Phone" }, new HashSet<string> { "Work" }).Select(call => call.RowID));
        Assert.Equal(4, LibraryQueries.Filtered(calls, none, none).Count);
        Assert.Equal([3, 2], LibraryQueries.OnDay(calls, new DateOnly(2026, 11, 27), Vilnius).Select(call => call.RowID));
        Assert.Equal(["Work", "Clients", "Personal"], LibraryQueries.AllTags(calls));
        Assert.Equal(new DateOnly(2026, 11, 28), LibraryQueries.LatestDay(calls, Vilnius.Instant(new DateTime(2026, 11, 29, 8, 0, 0)), Vilnius));
        Assert.Equal(new DateOnly(2026, 11, 28), LibraryQueries.LatestDay(calls, Vilnius.Instant(new DateTime(2026, 11, 28, 8, 0, 0)), Vilnius));
        Assert.Equal(new DateOnly(2026, 11, 29), LibraryQueries.LatestDay([], Vilnius.Instant(new DateTime(2026, 11, 29, 8, 0, 0)), Vilnius));
        Assert.Equal(3, LibraryQueries.NeighbourOf(calls[0], calls)?.RowID);
        Assert.Equal(2, LibraryQueries.NeighbourOf(calls[3], calls)?.RowID);
        Assert.Null(LibraryQueries.NeighbourOf(calls[0], [calls[0]]));
        Assert.Equal(["Phone call", "Phone", "Manual", "Teams"],
            [calls[2].ChannelName, Recording.SourceTitle("Phone"), Recording.SourceTitle(calls[1].SourceKey), Recording.SourceTitle("Teams")]);
        Assert.True(calls[2].IsPhoneCall && calls[1].TitleOrChannel == "Recording" && calls[0].Heading == "Zoom call" && calls[0].DurationShort == "–");
    }

    [Fact]
    public void TagsAreAddedOnceInTheSpellingAlreadyInUse()
    {
        var known = LibraryQueries.AllTags(calls);
        Assert.Equal(["Personal", "Work"], LibraryQueries.TagsAdding(" work ", calls[2], known));
        Assert.Null(LibraryQueries.TagsAdding("WORK", calls[1], known));
        Assert.Null(LibraryQueries.TagsAdding("  ", calls[1], known));
        Assert.Equal(["Work", "Naujas"], LibraryQueries.TagsAdding("Naujas", calls[1], known));
    }

    [Fact]
    public void SearchFindsWordsInTheCallDetailsOrItsTranscript()
    {
        var titled = calls[1] with { Title = "Sąskaita", SummaryLong = "Aptarė biudžetą.", Notes = "Perskambinti" };
        Recording[] listed = [calls[0], titled, calls[2]];
        var hit = new TranscriptSearchHit(
            new TranscriptSegment { Id = 9, RecordingId = 2, Channel = TranscriptChannel.Them, StartTime = 0, EndTime = 1, Text = "sąskaita" },
            calls[2], "«sąskaita»");
        var results = LibraryQueries.SearchResults(" saskaita ", listed, [hit, hit with { Snippet = "later" }]);
        Assert.Equal([new SearchResult(titled, null), new SearchResult(calls[2], "«sąskaita»")], results);
        Assert.Equal([3], LibraryQueries.SearchResults("BIUDZ persk", listed, []).Select(result => result.Id));
        Assert.Empty(LibraryQueries.SearchResults("   ", listed, [hit]));
        Assert.Equal([4], LibraryQueries.SearchResults("clients zoom", listed, []).Select(result => result.Id));
    }

    [Fact]
    public void TheArchiveCalendarLaysOutWholeWeeksAndCountsCalls()
    {
        var cells = ArchiveCalendar.Cells(new DateOnly(2026, 11, 15), DayOfWeek.Monday);
        Assert.Equal(42, cells.Count);
        Assert.Equal(new ArchiveCalendar.Cell(new DateOnly(2026, 10, 26), false), cells[0]);
        Assert.Equal(new ArchiveCalendar.Cell(new DateOnly(2026, 11, 1), true), cells[6]);
        Assert.Equal(new ArchiveCalendar.Cell(new DateOnly(2026, 12, 6), false), cells[^1]);
        Assert.Equal(35, ArchiveCalendar.Cells(new DateOnly(2026, 11, 1), DayOfWeek.Sunday).Count);
        Assert.Equal(28, ArchiveCalendar.Cells(new DateOnly(2026, 2, 10), DayOfWeek.Sunday).Count);
        Assert.Equal(new DateOnly(2026, 1, 1), ArchiveCalendar.ShiftingMonth(new DateOnly(2025, 11, 30), 2));

        var counts = ArchiveCalendar.Counts(calls, Vilnius);
        Assert.True(counts[new DateOnly(2026, 11, 27)] == 2 && counts[new DateOnly(2026, 10, 31)] == 1 && counts.Count == 3);
        Assert.Equal(["Mo", "Tu", "We", "Th", "Fr", "Sa", "Su"], ArchiveCalendar.WeekdaySymbols(CultureInfo.GetCultureInfo("en-GB")));
        Assert.Equal(["Su", "Mo"], ArchiveCalendar.WeekdaySymbols(CultureInfo.GetCultureInfo("en-US")).Take(2));
        Assert.Equal(["ن", "ث", "ر", "خ", "ج", "س", "ح"], ArchiveCalendar.WeekdaySymbols(CultureInfo.GetCultureInfo("ar-GB")));
        Assert.Equal(["א׳", "ב׳", "ג׳", "ד׳", "ה׳", "ו׳", "ש׳"], ArchiveCalendar.WeekdaySymbols(CultureInfo.GetCultureInfo("he-IL")));
        Assert.Equal(["T2", "T3", "T4", "T5", "T6", "T7", "CN"], ArchiveCalendar.WeekdaySymbols(CultureInfo.GetCultureInfo("vi-VN")));
        Assert.Equal(["L", "M", "X", "J", "V", "S", "D"], ArchiveCalendar.WeekdaySymbols(CultureInfo.GetCultureInfo("es-ES")));
        Assert.Equal(7, ArchiveCalendar.WeekdaySymbols(CultureInfo.GetCultureInfo("fi-FI")).Distinct().Count());
        Assert.All(AppLanguage.Codes, code =>
        {
            var symbols = ArchiveCalendar.WeekdaySymbols(CultureInfo.GetCultureInfo(code));
            Assert.True(symbols.Distinct().Count() == 7 && symbols.All(symbol => symbol.Length is > 0 and <= 3), $"{code}: {string.Join(" ", symbols)}");
        });
        Assert.Equal(["no calls", "3 calls"], [ArchiveCalendar.CallsLabel(0), ArchiveCalendar.CallsLabel(3)]);
    }
}
