using System.Text.Json;

namespace DigisensusRecorder.Core.Tests;

public class SpeakerTests
{
    private static Recording Recording(ValueList<Speaker>? speakers) => new()
    {
        FileName = "rec.ogg", StartedAt = DateTimeOffset.UtcNow, AutoStarted = false, Format = "ogg", SizeBytes = 1,
        TranscriptStatus = TranscriptStatus.Done, FileMissing = false, Speakers = speakers,
    };

    private static TranscriptSegment Them(int? speaker) =>
        new() { RecordingId = 1, Channel = TranscriptChannel.Them, Speaker = speaker, StartTime = 0, EndTime = 1, Text = "Labas" };

    private static JsonElement Response(string json) => Assert.NotNull(JsonRead.Object(json));

    private static Task<JsonElement> NoSplitExpected(string file, CancellationToken cancellation)
    {
        Assert.Fail("the server labelled speakers: no channel split expected");
        return Task.FromResult(JsonRead.EmptyObject);
    }

    [Fact]
    public async Task OtherSideSpeakersAreNumberedInTheOrderTheyFirstSpeak()
    {
        var response = Response("""
            {"dialogue": [
                {"speaker": "Agent", "start": 0.0, "end": 1.0, "text": "Hello everyone"},
                {"speaker": "speaker_2", "start": 1.2, "end": 2.0, "text": "Hi"},
                {"speaker": "speaker_0", "start": 2.1, "end": 3.0, "text": "Morning"},
                {"speaker": "speaker_2", "start": 3.1, "end": 4.0, "text": "Shall we start?"},
                {"speaker": "speaker_2", "start": 4.2, "end": 5.0, "text": "I have the numbers."},
                {"speaker": "Customer", "start": 5.2, "end": 5.5, "text": "Yes"}
            ]}
            """);
        using var world = new World();
        var result = await world.TranscriptionClient(new TranscriptionSettings()).FinishAsync(response, "/dev/null", NoSplitExpected);
        Assert.Equal([TranscriptChannel.Me, TranscriptChannel.Them, TranscriptChannel.Them, TranscriptChannel.Them], result.Turns.Select(turn => turn.Channel));
        Assert.Equal([null, 0, 1, 0], result.Turns.Select(turn => turn.Speaker));
        Assert.Equal("Shall we start? I have the numbers. Yes", result.Turns[3].Text);
    }

    [Fact]
    public async Task WordsOutsideEverySpeakerGoToTheClosestOne()
    {
        var response = Response("""
            {"dialogue": [
                {"speaker": "speaker_0", "start": 0.0, "end": 4.0, "text": "We start in October."},
                {"speaker": "Customer", "start": 4.1, "end": 4.2, "text": "Mm"},
                {"speaker": "Customer", "start": 8.5, "end": 8.8, "text": "Well,"},
                {"speaker": "speaker_1", "start": 9.0, "end": 12.0, "text": "and the budget?"},
                {"speaker": "Agent", "start": 13.0, "end": 14.0, "text": "Approved."}
            ]}
            """);
        using var world = new World();
        var result = await world.TranscriptionClient(new TranscriptionSettings()).FinishAsync(response, "/dev/null", NoSplitExpected);
        Assert.Equal([0, 1, null], result.Turns.Select(turn => turn.Speaker));
        Assert.Equal("Well, and the budget?", result.Turns[1].Text);
        Assert.Equal("We start in October. Mm", result.Turns[0].Text);
    }

    [Fact]
    public async Task ACallWithoutSpeakerNumbersStaysUnnumbered()
    {
        var response = Response("""
            {"dialogue": [
                {"speaker": "Agent", "start": 0.0, "end": 1.0, "text": "Hello"},
                {"speaker": "Customer", "start": 1.5, "end": 2.0, "text": "Hi"}
            ]}
            """);
        using var world = new World();
        var result = await world.TranscriptionClient(new TranscriptionSettings()).FinishAsync(response, "/dev/null", NoSplitExpected);
        Assert.Equal([null, null], result.Turns.Select(turn => turn.Speaker));
    }

    [Fact]
    public void LabelsUseNamesThenNumbersAndStayThemForASingleVoice()
    {
        var meeting = Recording([new Speaker(0, "Anna", false), new Speaker(1, null, false)]);
        Assert.Equal("Anna", meeting.ExportLabel(Them(0), localized: false));
        Assert.Equal("Speaker 2", meeting.ExportLabel(Them(1), localized: false));
        Assert.Equal("Them", meeting.ExportLabel(Them(null), localized: false));
        Assert.Equal("Me", meeting.ExportLabel(
            new TranscriptSegment { RecordingId = 1, Channel = TranscriptChannel.Me, StartTime = 0, EndTime = 1, Text = "Hi" }, localized: false));
        Assert.Equal(1, meeting.SpeakerNumber("Speaker 2"));
        Assert.Null(meeting.SpeakerNumber("Speaker 3"));
        Assert.Null(meeting.SpeakerNumber("Them"));

        var call = Recording([new Speaker(0, null, false)]);
        Assert.Equal("Them", call.ExportLabel(Them(0), localized: false));
        Assert.Equal(0, call.SpeakerOf(Them(0))?.Number);
        Assert.Equal(0, call.SpeakerNumber("Them"));
        Assert.Null(Recording(null).SpeakerOf(Them(0)));
    }

    [Fact]
    public void SummaryReadsOnlyRealSpeakerNames()
    {
        var summary = SummaryClient.Parse("""
            {"headline": "Budget review.", "summary": "They went through the budget.",
             "speakers": {"Speaker 1": " Anna ", "Speaker 2": "unknown", "Them": "Speaker 3", "Speaker 4": null}}
            """);
        Assert.Equal(new Dictionary<string, string> { ["Speaker 1"] = "Anna" }, summary.SpeakerNames);
    }

    [Fact]
    public void AiNamesFillInButNeverReplaceWhatYouTyped()
    {
        using var database = AppDatabase.InMemory();
        var id = Assert.NotNull(database.SaveRecording(Recording(null)).Id);
        database.SaveTranscript(id,
        [
            new TranscriptSegment { RecordingId = id, Channel = TranscriptChannel.Me, StartTime = 0, EndTime = 1, Text = "Hello" },
            new TranscriptSegment { RecordingId = id, Channel = TranscriptChannel.Them, Speaker = 0, StartTime = 1, EndTime = 2, Text = "I'm Anna" },
            new TranscriptSegment { RecordingId = id, Channel = TranscriptChannel.Them, Speaker = 1, StartTime = 2, EndTime = 3, Text = "Tom here" },
        ], "en", "test");
        Assert.Equal([0, 1], database.Recording(id)?.Speakers?.Select(speaker => speaker.Number));
        Assert.Equal([null, 0, 1], database.Segments(id).Select(segment => segment.Speaker));

        database.SetSpeakerName("Thomas", 1, id);
        database.SaveSummary(new CallSummary("Intro.", "Intro.")
        {
            SpeakerNames = new Dictionary<string, string> { ["Speaker 1"] = "Anna", ["Speaker 2"] = "Tom" },
        }, "test", id);
        var named = Assert.IsType<ValueList<Speaker>>(database.Recording(id)?.Speakers);
        Assert.Equal(["Anna", "Thomas"], named.Select(speaker => speaker.Name));
        Assert.Equal([false, true], named.Select(speaker => speaker.NamedByYou));

        database.SaveTranscript(id,
            [new TranscriptSegment { RecordingId = id, Channel = TranscriptChannel.Them, StartTime = 0, EndTime = 1, Text = "Labas" }],
            "lt", "test");
        Assert.Null(database.Recording(id)?.Speakers);
    }
}
