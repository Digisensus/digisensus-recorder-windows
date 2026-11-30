namespace DigisensusRecorder.Core.Tests;

public class TranscriptSearchTests
{
    private readonly TranscriptSegment[] segments =
    [
        new() { RecordingId = 1, Channel = TranscriptChannel.Me, StartTime = 0, EndTime = 2, Text = "Sveiki, čia Jonas." },
        new() { RecordingId = 1, Channel = TranscriptChannel.Them, StartTime = 2.5, EndTime = 5, Text = "Labas, Jonai. Cia Ona." },
        new() { RecordingId = 1, Channel = TranscriptChannel.Me, StartTime = 6, EndTime = 8, Text = "Price is fine, the PRICE list too." },
    ];

    [Fact]
    public void FindsEveryOccurrenceIgnoringCaseAndAccents()
    {
        var matches = TranscriptSearch.Matches(" cia ", segments);
        Assert.Equal([0, 1], matches.Select(match => match.Segment));
        Assert.Equal(["čia", "Cia"], matches.Select(match => match.Of(segments[match.Segment].Text)));
        Assert.Equal([2, 2], TranscriptSearch.Matches("price", segments).Select(match => match.Segment));
    }

    [Fact]
    public void EmptyQueryFindsNothing()
    {
        Assert.Empty(TranscriptSearch.Matches("  ", segments));
        Assert.Empty(TranscriptSearch.Matches("budget", segments));
    }

    [Fact]
    public void PlaybackFollowsTheLineThatStartedLast()
    {
        Assert.Equal(0, TranscriptSearch.SpokenSegment(0, segments));
        Assert.Equal(0, TranscriptSearch.SpokenSegment(2.2, segments));
        Assert.Equal(1, TranscriptSearch.SpokenSegment(2.5, segments));
        Assert.Equal(2, TranscriptSearch.SpokenSegment(100, segments));
        Assert.Null(TranscriptSearch.SpokenSegment(1, []));
    }
}
