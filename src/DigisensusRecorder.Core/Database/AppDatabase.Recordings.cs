namespace DigisensusRecorder.Core;

public sealed partial class AppDatabase
{
    public Recording SaveRecording(Recording recording) =>
        Write(access =>
        {
            if (FetchRecording(access, recording.FileName) is { } existing)
            {
                var refreshed = existing with
                {
                    SizeBytes = recording.SizeBytes,
                    Duration = recording.Duration ?? existing.Duration,
                    FileMissing = false,
                    Notes = existing.Notes ?? recording.Notes,
                };
                Update(access, refreshed);
                return refreshed;
            }
            return Insert(access, recording);
        });

    public void SetFile(long sizeBytes, double duration, long recordingID) =>
        Modify(recordingID, recording => recording with { SizeBytes = sizeBytes, Duration = duration, FileMissing = false });

    public void SetTitleAndNotes(string? title, string? notes, long recordingID) =>
        Modify(recordingID, recording => recording with { Title = title, Notes = notes });

    public string? StartSubmission(long recordingID)
    {
        string? key = null;
        Modify(recordingID, recording =>
        {
            key = recording.SubmissionStatus == SubmissionStatus.Done ? NewKey() : recording.SubmissionKey ?? NewKey();
            return recording with { SubmissionStatus = SubmissionStatus.Pending, SubmissionError = null, SubmissionKey = key };
        });
        return key;

        static string NewKey() => Guid.NewGuid().ToString().ToUpperInvariant();
    }

    public void FinishSubmission(long recordingID, string? error, DateTimeOffset at) =>
        Modify(recordingID, recording => recording with
        {
            SubmissionStatus = error is null ? SubmissionStatus.Done : SubmissionStatus.Failed,
            SubmissionError = error,
            SubmittedAt = error is null ? at : recording.SubmittedAt,
        });

    public void FailPendingSubmissions(string error)
    {
        var pending = Read(access => access.Fetch("SELECT * FROM recording WHERE submissionStatus = $status", ReadRecording,
            ("$status", SubmissionStatus.Pending.RawValue())));
        foreach (var recording in pending) FinishSubmission(recording.RowID, error, recording.StartedAt);
    }

    public void DeleteRecording(long id) =>
        Write(access =>
        {
            if (access.Execute("DELETE FROM recording WHERE id = $id", ("$id", id)) > 0) access.RecordingsChanged = true;
        });

    public Recording? Recording(string fileName) => Read(access => FetchRecording(access, fileName));

    public Recording? Recording(long id) => Read(access => FetchRecording(access, id));

    public IReadOnlySet<string> KnownFileNames() =>
        Read(access => access.Fetch("SELECT fileName FROM recording", row => row.Required(row.Text("fileName"), "fileName"))
            .ToHashSet(StringComparer.Ordinal));

    public void MarkMissing(IReadOnlySet<string> except) =>
        Write(access =>
        {
            foreach (var recording in access.Fetch("SELECT * FROM recording", ReadRecording))
            {
                var missing = !except.Contains(recording.FileName);
                if (recording.FileMissing != missing) Update(access, recording with { FileMissing = missing });
            }
        });

    public IReadOnlyList<Recording> Recordings() =>
        Read(access => access.Fetch("SELECT * FROM recording WHERE fileMissing = 0 ORDER BY startedAt DESC", ReadRecording));
}
