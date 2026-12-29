namespace DigisensusRecorder.Core;

public sealed partial class AppDatabase
{
    private const string RecordingColumns =
        "fileName, startedAt, duration, sourceLabel, sourceBundleID, autoStarted, format, sizeBytes, title, notes, "
        + "transcriptStatus, transcriptLanguage, transcriptModel, fileMissing, summaryShort, summaryLong, summaryModel, "
        + "summaryTopic, summaryPoints, summaryDecisions, summaryActions, speakers, tags, transcriptJobID, "
        + "transcriptJobStartedAt, transcriptJobPolls, submissionStatus, submittedAt, submissionError, submissionKey";

    private static readonly string RecordingInsert =
        $"INSERT INTO recording (id, {RecordingColumns}) VALUES ($id, {Placeholders(RecordingColumns)})";

    private static readonly string RecordingUpdate =
        $"UPDATE recording SET {Assignments(RecordingColumns)} WHERE id = $id";

    private const string SegmentColumns = "recordingId, channel, speaker, startTime, endTime, text";

    private const string AgreementColumns =
        "recordingId, title, kind, owner, day, time, durationMinutes, quote, atSeconds, status";

    private static string Placeholders(string columns) =>
        string.Join(", ", columns.Split(", ").Select(column => "$" + column));

    private static string Assignments(string columns) =>
        string.Join(", ", columns.Split(", ").Select(column => $"{column} = ${column}"));

    private static (string Name, object? Value)[] Arguments(Recording recording) =>
    [
        ("$id", recording.Id),
        ("$fileName", recording.FileName),
        ("$startedAt", DatabaseDate.Text(recording.StartedAt)),
        ("$duration", recording.Duration),
        ("$sourceLabel", recording.SourceLabel),
        ("$sourceBundleID", recording.SourceBundleID),
        ("$autoStarted", recording.AutoStarted),
        ("$format", recording.Format),
        ("$sizeBytes", recording.SizeBytes),
        ("$title", recording.Title),
        ("$notes", recording.Notes),
        ("$transcriptStatus", recording.TranscriptStatus.RawValue()),
        ("$transcriptLanguage", recording.TranscriptLanguage),
        ("$transcriptModel", recording.TranscriptModel),
        ("$fileMissing", recording.FileMissing),
        ("$summaryShort", recording.SummaryShort),
        ("$summaryLong", recording.SummaryLong),
        ("$summaryModel", recording.SummaryModel),
        ("$summaryTopic", recording.SummaryTopic),
        ("$summaryPoints", recording.SummaryPoints is { } points ? DatabaseJson.Strings(points) : null),
        ("$summaryDecisions", recording.SummaryDecisions is { } decisions ? DatabaseJson.Decisions(decisions) : null),
        ("$summaryActions", recording.SummaryActions is { } actions ? DatabaseJson.Actions(actions) : null),
        ("$speakers", recording.Speakers is { } speakers ? DatabaseJson.Speakers(speakers) : null),
        ("$tags", DatabaseJson.Strings(recording.Tags)),
        ("$transcriptJobID", recording.TranscriptJobID),
        ("$transcriptJobStartedAt", recording.TranscriptJobStartedAt is { } started ? DatabaseDate.Text(started) : null),
        ("$transcriptJobPolls", recording.TranscriptJobPolls),
        ("$submissionStatus", recording.SubmissionStatus.RawValue()),
        ("$submittedAt", recording.SubmittedAt is { } submitted ? DatabaseDate.Text(submitted) : null),
        ("$submissionError", recording.SubmissionError),
        ("$submissionKey", recording.SubmissionKey),
    ];

    private static Recording ReadRecording(Row row) => new()
    {
        Id = row.Integer("id"),
        FileName = row.Required(row.Text("fileName"), "fileName"),
        StartedAt = row.Required(row.Date("startedAt"), "startedAt"),
        Duration = row.Number("duration"),
        SourceLabel = row.Text("sourceLabel"),
        SourceBundleID = row.Text("sourceBundleID"),
        AutoStarted = row.Flag("autoStarted"),
        Format = row.Required(row.Text("format"), "format"),
        SizeBytes = row.Required(row.Integer("sizeBytes"), "sizeBytes"),
        Title = row.Text("title"),
        Notes = row.Text("notes"),
        TranscriptStatus = row.Required(TranscriptStatusExtensions.FromRawValue(row.Text("transcriptStatus")), "transcriptStatus"),
        TranscriptLanguage = row.Text("transcriptLanguage"),
        TranscriptModel = row.Text("transcriptModel"),
        FileMissing = row.Flag("fileMissing"),
        SummaryShort = row.Text("summaryShort"),
        SummaryLong = row.Text("summaryLong"),
        SummaryModel = row.Text("summaryModel"),
        SummaryTopic = row.Text("summaryTopic"),
        SummaryPoints = row.Text("summaryPoints") is { } points ? DatabaseJson.ReadStrings(points) : null,
        SummaryDecisions = row.Text("summaryDecisions") is { } decisions ? DatabaseJson.ReadDecisions(decisions) : null,
        SummaryActions = row.Text("summaryActions") is { } actions ? DatabaseJson.ReadActions(actions) : null,
        Speakers = row.Text("speakers") is { } speakers ? DatabaseJson.ReadSpeakers(speakers) : null,
        Tags = DatabaseJson.ReadStrings(row.Required(row.Text("tags"), "tags")),
        TranscriptJobID = row.Text("transcriptJobID"),
        TranscriptJobStartedAt = row.Date("transcriptJobStartedAt"),
        TranscriptJobPolls = (int)row.Required(row.Integer("transcriptJobPolls"), "transcriptJobPolls"),
        SubmissionStatus = row.Required(SubmissionStatusExtensions.FromRawValue(row.Text("submissionStatus")), "submissionStatus"),
        SubmittedAt = row.Date("submittedAt"),
        SubmissionError = row.Text("submissionError"),
        SubmissionKey = row.Text("submissionKey"),
    };

    private static TranscriptSegment ReadSegment(Row row) => new()
    {
        Id = row.Integer("id"),
        RecordingId = row.Required(row.Integer("recordingId"), "recordingId"),
        Channel = row.Integer("channel") switch
        {
            0 => TranscriptChannel.Them,
            1 => TranscriptChannel.Me,
            _ => throw new InvalidDataException("The stored channel cannot be read."),
        },
        Speaker = (int?)row.Integer("speaker"),
        StartTime = row.Required(row.Number("startTime"), "startTime"),
        EndTime = row.Required(row.Number("endTime"), "endTime"),
        Text = row.Required(row.Text("text"), "text"),
    };

    private static Agreement ReadAgreement(Row row) => new()
    {
        Id = row.Integer("id"),
        RecordingId = row.Required(row.Integer("recordingId"), "recordingId"),
        Title = row.Required(row.Text("title"), "title"),
        Kind = row.Required(AgreementRawValues.KindFromRawValue(row.Text("kind")), "kind"),
        Owner = row.Text("owner") is { } owner ? row.Required(OwnerExtensions.FromRawValue(owner), "owner") : null,
        Day = row.Required(row.Text("day"), "day"),
        Time = row.Text("time"),
        DurationMinutes = (int?)row.Integer("durationMinutes"),
        Quote = row.Text("quote"),
        AtSeconds = row.Number("atSeconds"),
        Status = row.Required(AgreementRawValues.StatusFromRawValue(row.Text("status")), "status"),
    };

    private static (string Name, object? Value)[] Arguments(Agreement agreement) =>
    [
        ("$id", agreement.Id),
        ("$recordingId", agreement.RecordingId),
        ("$title", agreement.Title),
        ("$kind", agreement.Kind.RawValue()),
        ("$owner", agreement.Owner?.RawValue()),
        ("$day", agreement.Day),
        ("$time", agreement.Time),
        ("$durationMinutes", agreement.DurationMinutes),
        ("$quote", agreement.Quote),
        ("$atSeconds", agreement.AtSeconds),
        ("$status", agreement.Status.RawValue()),
    ];

    private static Recording? FetchRecording(Access access, long id) =>
        access.Fetch("SELECT * FROM recording WHERE id = $id", ReadRecording, ("$id", id)).FirstOrDefault();

    private static Recording? FetchRecording(Access access, string fileName) =>
        access.Fetch("SELECT * FROM recording WHERE fileName = $fileName LIMIT 1", ReadRecording, ("$fileName", fileName)).FirstOrDefault();

    private static Recording Insert(Access access, Recording recording)
    {
        access.Execute(RecordingInsert, Arguments(recording));
        access.RecordingsChanged = true;
        return recording with { Id = access.InsertedRowID() };
    }

    private static void Update(Access access, Recording recording)
    {
        var changed = recording.Id is null ? 0 : access.Execute(RecordingUpdate, Arguments(recording));
        if (changed == 0) throw new RecordNotFoundException(Core.Recording.DatabaseTableName, recording.Id);
        access.RecordingsChanged = true;
    }

    private void Modify(long recordingID, Func<Recording, Recording?> change) =>
        Write(access =>
        {
            if (FetchRecording(access, recordingID) is not { } recording) return;
            if (change(recording) is { } changed) Update(access, changed);
        });
}
