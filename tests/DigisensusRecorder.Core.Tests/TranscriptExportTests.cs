namespace DigisensusRecorder.Core.Tests;

public class TranscriptExportTests
{
    private readonly TranscriptExport export = new(
        new Recording
        {
            FileName = "rec-2026-10-25_09-21-41-Meet.ogg", StartedAt = DateTimeOffset.FromUnixTimeSeconds(1_792_920_000),
            Duration = 75, SourceLabel = "Meet", AutoStarted = true, Format = "ogg", SizeBytes = 1,
            Title = "Planning", TranscriptStatus = TranscriptStatus.Done, FileMissing = false, SummaryLong = "Meeting next week.",
            SummaryDecisions = [new Decision("Meet on Google Meet", "Both prefer video.", Owner.You, Owner.Both)],
            SummaryActions = [new ActionItem("Send the link", Owner.You, "by Tuesday", Done: true)],
        },
        [
            new TranscriptSegment { RecordingId = 1, Channel = TranscriptChannel.Them, StartTime = 1.25, EndTime = 4, Text = "Labas, kada susitinkam?" },
            new TranscriptSegment { RecordingId = 1, Channel = TranscriptChannel.Me, StartTime = 65, EndTime = 70.5, Text = """Trečiadienį 17:30, "Google Meet" """.Trim() },
        ])
    {
        Agreements = [new Agreement { RecordingId = 1, Title = "Susitikimas", Kind = AgreementKind.Meeting, Day = "2026-11-04", Time = "17:30" }],
    };

    [Fact]
    public void PlainTextHasTimesAndSpeakers()
    {
        var lines = export.Render(TranscriptFormat.Text).Split("\n");
        Assert.Equal("Planning", lines[0]);
        Assert.Contains("[0:01] Them: Labas, kada susitinkam?", lines);
        Assert.Contains("""[1:05] Me: Trečiadienį 17:30, "Google Meet" """.Trim(), lines);
    }

    [Fact]
    public void CsvQuotesFieldsAndStartsWithAByteOrderMark()
    {
        var csv = export.Render(TranscriptFormat.Csv);
        Assert.Equal(0xFEFF, csv[0]);
        Assert.StartsWith("Time,Speaker,Text,Start seconds,End seconds\r\n", csv[1..]);
        Assert.Contains("""0:01,Them,"Labas, kada susitinkam?",1.25,4.00""", csv);
        Assert.Contains(""""1:05,Me,"Trečiadienį 17:30, ""Google Meet""",65.00,70.50"""", csv);
    }

    [Fact]
    public void JsonCarriesTheCallAndItsTranscript()
    {
        var document = Assert.NotNull(JsonRead.Object(export.Render(TranscriptFormat.Json)));
        Assert.Equal("Planning", document.Str("title"));
        Assert.Equal("Meeting next week.", document.Str("summary"));
        Assert.Equal(["Them", "Me"], document.Objs("transcript")?.Select(turn => turn.Str("speaker")));
        Assert.Equal("2026-11-04", document.Objs("agreements")?[0].Str("date"));
    }

    [Fact]
    public void SubtitlesUseMillisecondClocks()
    {
        Assert.StartsWith("1\n00:00:01,250 --> 00:00:04,000\nThem: Labas, kada susitinkam?\n", export.Render(TranscriptFormat.Srt));
    }

    [Fact]
    public void MarkdownListsDecisionsActionsAndWhatWasAgreed()
    {
        var markdown = export.Render(TranscriptFormat.Markdown);
        Assert.Contains("## Decisions\n\n- Meet on Google Meet (Both prefer video.), suggested by You, agreed by Both\n", markdown);
        Assert.Contains("## Action items\n\n- [x] Send the link (You, by Tuesday)\n", markdown);
        Assert.Contains("## Agreed in this call\n\n- 2026-11-04 17:30: Susitikimas\n", markdown);
    }

    [Fact]
    public void FormatNamesAcceptTheUsualSpellings()
    {
        Assert.True(TranscriptFormatExtensions.Named("MD") == TranscriptFormat.Markdown && TranscriptFormatExtensions.Named("txt") == TranscriptFormat.Text);
        Assert.Null(TranscriptFormatExtensions.Named("docx"));
    }

    [Fact]
    public void JsonIsLaidOutTheWayTheMacAppWritesIt()
    {
        var json = export.Render(TranscriptFormat.Json);
        Assert.StartsWith("{\n  \"actions\" : [\n    {\n      \"done\" : true,\n      \"due\" : \"by Tuesday\",\n      \"owner\" : \"you\",\n      \"text\" : \"Send the link\"\n    }\n  ],\n  \"agreements\" : [\n", json);
        Assert.Contains("  \"duration_seconds\" : 75,\n", json);
        Assert.Contains("  \"started_at\" : \"2026-10-25T09:20:00Z\",\n", json);
        Assert.Contains("      \"start\" : 1.25,\n", json);
        Assert.Contains("\\\"Google Meet\\\"", json);
        Assert.EndsWith("  ]\n}\n", json);
        Assert.Equal("{\n  \"a\" : [\n\n  ],\n  \"b\" : {\n\n  },\n  \"c\" : \"x/y ž\"\n}",
            JsonText.Pretty(new Dictionary<string, object?> { ["c"] = "x/y ž", ["a"] = Array.Empty<string>(), ["b"] = new Dictionary<string, object?>() }));
        Assert.Equal("[{\"atSeconds\":184,\"done\":false,\"text\":\"a\\/b ž \\u0001\\n\"}]",
            JsonText.Compact(new[] { new Dictionary<string, object?> { ["text"] = "a/b ž \u0001\n", ["done"] = false, ["atSeconds"] = 184.0 } }));
    }

    [Fact]
    public void SecondsAreWrittenWithTwoDecimalsLikeTheMacApp()
    {
        Assert.Equal(["1.00", "2.67", "0.12", "70.50", "0.38", "1.62", "3.88"],
            new[] { 1.005, 2.675, 0.125, 70.5, 0.375, 1.625, 3.875 }.Select(Strings.FixedTwoDecimals));
        Assert.Equal(["0:59", "1:00", "1:01:05"], new[] { 59.9, 60, 3665 }.Select(Clock.Text));
        Assert.Equal(["1 min", "1 hr", "1 hr, 5 min", "45 min"], new[] { 10.0, 3600, 3900, 2710 }.Select(Recording.MinutesText));
        Assert.Equal("Planning- part 1-2.srt",
            (export with { Recording = export.Recording with { Title = "Planning: part 1/2" } }).SuggestedFileName(TranscriptFormat.Srt));
    }
}
