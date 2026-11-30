namespace DigisensusRecorder.Core.Tests;

public class AppDatabaseTests
{
    private static (AppDatabase Database, long Id) Database()
    {
        var database = AppDatabase.InMemory();
        var recording = database.SaveRecording(new Recording
        {
            FileName = "rec-2026-01-01_10-00-00-Zoom.ogg", StartedAt = DateTimeOffset.UtcNow, Duration = 60, SourceLabel = "Zoom",
            SourceBundleID = "us.zoom.xos", AutoStarted = true, Format = "ogg", SizeBytes = 1000,
            TranscriptStatus = TranscriptStatus.None, FileMissing = false,
        });
        var id = Assert.NotNull(recording.Id);
        database.SaveTranscript(id,
        [
            new TranscriptSegment
            {
                RecordingId = id, Channel = TranscriptChannel.Them, StartTime = 0, EndTime = 4,
                Text = "Labas, ačiū kad prisijungei prie skambučio",
            },
            new TranscriptSegment
            {
                RecordingId = id, Channel = TranscriptChannel.Me, StartTime = 4, EndTime = 9,
                Text = "Sveiki, aptarkime sąskaitą faktūrą ir biudžetą",
            },
        ], "lt", "test");
        return (database, id);
    }

    private static Agreement Meeting(string title, string day) =>
        new() { RecordingId = 0, Title = title, Kind = AgreementKind.Meeting, Day = day };

    [Fact]
    public void SavingTheSameFileAgainKeepsTheRow()
    {
        var (database, id) = Database();
        using var _ = database;
        database.SetTitleAndNotes("Kickoff", null, id);
        var titled = Assert.IsType<Recording>(database.Recording(id));

        var refreshed = titled with { Title = null, SizeBytes = 2000 };
        var again = database.SaveRecording(refreshed);
        Assert.Equal(id, again.Id);
        Assert.Equal("Kickoff", again.Title);
        Assert.Equal(2000, again.SizeBytes);
    }

    [Fact]
    public void EditingTheTitleKeepsTheTranscriptStatus()
    {
        var (database, id) = Database();
        using var _ = database;
        var before = Assert.IsType<Recording>(database.Recording(id));
        database.SetTitleAndNotes("Budget", "Call back", id);
        var after = Assert.IsType<Recording>(database.Recording(id));
        Assert.True(after.Title == "Budget" && after.Notes == "Call back");
        Assert.Equal(before.TranscriptStatus, after.TranscriptStatus);
    }

    [Fact]
    public void SearchFoldsDiacriticsAndMatchesPrefixes()
    {
        var (database, _) = Database();
        using var owned = database;
        var hits = database.SearchTranscripts("aciu");
        Assert.Single(hits);
        Assert.Equal(TranscriptChannel.Them, hits[0].Segment.Channel);
        Assert.Contains("«ačiū»", hits[0].Snippet);
        Assert.Single(database.SearchTranscripts("biudz sask"));
        Assert.Empty(database.SearchTranscripts("nothing here"));
    }

    [Fact]
    public void DeletingARecordingRemovesItsTranscript()
    {
        var (database, id) = Database();
        using var _ = database;
        database.DeleteRecording(id);
        var leftovers = database.Read(access =>
            access.Fetch("SELECT count(*) AS found FROM transcriptSegment", row => row.Integer("found") ?? 0)[0]
            + access.Fetch("SELECT count(*) AS found FROM transcriptSegment_ft", row => row.Integer("found") ?? 0)[0]);
        Assert.Equal(0, leftovers);
    }

    [Fact]
    public void ANewTranscriptClearsTheOldSummary()
    {
        var (database, id) = Database();
        using var _ = database;
        database.SaveSummary(new CallSummary("One", "Two") { Topic = "Topic", Tags = ["Work"] }, "m", id);
        Assert.Equal("Topic", database.Recording(id)?.SummaryTopic);
        database.SaveTranscript(id, [], null, null);
        var recording = Assert.IsType<Recording>(database.Recording(id));
        Assert.Null(recording.SummaryShort);
        Assert.Equal(["Work"], recording.Tags);
    }

    [Fact]
    public void ANewSummaryReplacesSuggestionsButKeepsWhatWasAdded()
    {
        var (database, id) = Database();
        using var _ = database;
        database.SaveSummary(new CallSummary("One", "Two") { Agreements = [Meeting("Demo", "2026-10-27"), Meeting("Invoice", "2026-10-30")] }, "m", id);
        var first = database.Agreements(id);
        Assert.Equal(["Demo", "Invoice"], first.Select(agreement => agreement.Title));
        Assert.All(first, agreement => Assert.True(agreement.RecordingId == id && agreement.Status == AgreementStatus.Suggested));

        database.SaveAgreement(first[0] with { Time = "10:00", Status = AgreementStatus.Added });
        database.SaveAgreement(first[1] with { Status = AgreementStatus.Dismissed });

        database.SaveSummary(new CallSummary("One", "Two") { Agreements = [Meeting("demo", "2026-10-27"), Meeting("Contract", "2026-11-03")] }, "m", id);
        var second = database.Agreements(id);
        Assert.Equal(["Demo", "Contract"], second.Select(agreement => agreement.Title));
        Assert.True(second[0].Status == AgreementStatus.Added && second[0].Time == "10:00");

        database.SaveTranscript(id, [], null, null);
        Assert.Equal(["Demo"], database.Agreements(id).Select(agreement => agreement.Title));
        database.DeleteRecording(id);
        Assert.Empty(database.Agreements(id));
    }

    [Fact]
    public void TickedActionsStayTickedWhenTheSummaryIsRedone()
    {
        var (database, id) = Database();
        using var _ = database;
        var first = new CallSummary("One", "Two")
        {
            Decisions = [new Decision("Go ahead")],
            Actions = [new ActionItem("Send the offer"), new ActionItem("Book a room")],
        };
        database.SaveSummary(first, "m", id);
        database.SetAction(0, true, id);
        database.SetAction(7, true, id);
        Assert.Equal([true, false], database.Recording(id)?.SummaryActions?.Select(action => action.Done));

        var again = new CallSummary("One", "Two") { Actions = [new ActionItem("Book a room"), new ActionItem("send the offer")] };
        database.SaveSummary(again, "m", id);
        var recording = Assert.IsType<Recording>(database.Recording(id));
        Assert.Equal([false, true], recording.SummaryActions?.Select(action => action.Done));
        Assert.Null(recording.SummaryDecisions);
    }

    [Fact]
    public void TranscriptionJobsSurviveARelaunch()
    {
        using var database = AppDatabase.InMemory();
        var saved = database.SaveRecording(new Recording
        {
            FileName = "rec-2026-01-02_10-00-00-Zoom.ogg", StartedAt = DateTimeOffset.UtcNow, Duration = 1800, SourceLabel = "Zoom",
            SourceBundleID = "us.zoom.xos", AutoStarted = true, Format = "ogg", SizeBytes = 1000,
            TranscriptStatus = TranscriptStatus.None, FileMissing = false,
        });
        var id = Assert.NotNull(saved.Id);
        Assert.Empty(database.PendingTranscriptions());

        var started = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        database.SetTranscriptJob("job-1", started, id);
        database.SetTranscriptJobPolls(42, id);
        var pending = database.PendingTranscriptions();
        Assert.Single(pending);
        Assert.Equal(TranscriptStatus.Pending, pending[0].TranscriptStatus);
        Assert.Equal("job-1", pending[0].TranscriptJobID);
        Assert.Equal(started, pending[0].TranscriptJobStartedAt);
        Assert.Equal(42, pending[0].TranscriptJobPolls);

        database.SaveTranscript(id, [], "lt", "parakeet");
        var done = Assert.IsType<Recording>(database.Recording(id));
        Assert.True(done.TranscriptStatus == TranscriptStatus.Done && done.TranscriptJobID is null && done.TranscriptJobPolls == 0);
        database.SetTranscriptJob("job-2", started, id);
        database.SetTranscriptStatus(TranscriptStatus.Failed, id);
        var failed = Assert.IsType<Recording>(database.Recording(id));
        Assert.True(failed.TranscriptJobID is null && failed.TranscriptJobStartedAt is null);
        Assert.Empty(database.PendingTranscriptions());
    }
}
