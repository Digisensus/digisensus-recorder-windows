namespace DigisensusRecorder.Core;

public sealed partial class AppDatabase
{
    public void SaveTranscript(long recordingID, IReadOnlyList<TranscriptSegment> segments, string? language, string? model) =>
        Write(access =>
        {
            access.Execute("DELETE FROM transcriptSegment WHERE recordingId = $recordingId", ("$recordingId", recordingID));
            foreach (var segment in segments)
            {
                access.Execute(
                    $"INSERT INTO transcriptSegment (id, {SegmentColumns}) VALUES ($id, {Placeholders(SegmentColumns)})",
                    ("$id", segment.Id), ("$recordingId", recordingID), ("$channel", (long)segment.Channel),
                    ("$speaker", segment.Speaker), ("$startTime", segment.StartTime), ("$endTime", segment.EndTime),
                    ("$text", segment.Text));
            }
            if (FetchRecording(access, recordingID) is { } recording)
            {
                Update(access, recording with
                {
                    TranscriptStatus = TranscriptStatus.Done,
                    TranscriptLanguage = language,
                    TranscriptModel = model,
                    TranscriptJobID = null,
                    TranscriptJobStartedAt = null,
                    TranscriptJobPolls = 0,
                    SummaryShort = null,
                    SummaryLong = null,
                    SummaryModel = null,
                    SummaryTopic = null,
                    SummaryPoints = null,
                    SummaryDecisions = null,
                    SummaryActions = null,
                    Speakers = Speaker.Found(segments),
                });
            }
            DeleteUnaddedAgreements(access, recordingID);
        });

    public void SaveSummary(CallSummary summary, string model, long recordingID) =>
        Write(access =>
        {
            if (FetchRecording(access, recordingID) is not { } recording) return;
            var doneBefore = (recording.SummaryActions ?? []).Where(action => action.Done)
                .Select(action => action.Text.Lowercased()).ToHashSet();
            var actions = summary.Actions.Select(action => action with { Done = doneBefore.Contains(action.Text.Lowercased()) }).ToValueList();
            var speakers = recording.Speakers;
            if (speakers is not null)
            {
                var named = speakers.ToList();
                foreach (var (label, name) in summary.SpeakerNames)
                {
                    if (recording.SpeakerNumber(label) is not { } number) continue;
                    var index = named.FindIndex(speaker => speaker.Number == number);
                    if (index < 0 || named[index].NamedByYou) continue;
                    named[index] = named[index] with { Name = name };
                }
                speakers = named.ToValueList();
            }
            Update(access, recording with
            {
                SummaryShort = summary.Headline,
                SummaryLong = summary.Summary,
                SummaryModel = model,
                SummaryTopic = summary.Topic,
                SummaryPoints = null,
                SummaryDecisions = summary.Decisions.Count == 0 ? null : summary.Decisions,
                SummaryActions = actions.Count == 0 ? null : actions,
                Speakers = speakers,
                Tags = recording.Tags.Count == 0 ? summary.Tags.Take(3).ToValueList() : recording.Tags,
            });
            DeleteUnaddedAgreements(access, recordingID);
            var added = FetchAgreements(access, recordingID).Select(agreement => agreement.DuplicateKey).ToHashSet();
            foreach (var agreement in summary.Agreements.Where(agreement => !added.Contains(agreement.DuplicateKey)))
            {
                access.Execute(
                    $"INSERT INTO agreement (id, {AgreementColumns}) VALUES ($id, {Placeholders(AgreementColumns)})",
                    Arguments(agreement with { RecordingId = recordingID }));
            }
        });

    private static void DeleteUnaddedAgreements(Access access, long recordingID) =>
        access.Execute("DELETE FROM agreement WHERE recordingId = $recordingId AND status <> $added",
            ("$recordingId", recordingID), ("$added", AgreementStatus.Added.RawValue()));

    private static List<Agreement> FetchAgreements(Access access, long recordingID) =>
        access.Fetch("SELECT * FROM agreement WHERE recordingId = $recordingId ORDER BY day, time, id", ReadAgreement,
            ("$recordingId", recordingID));

    public IReadOnlyList<Agreement> Agreements(long recordingID) => Read(access => FetchAgreements(access, recordingID));

    public void SaveAgreement(Agreement agreement) =>
        Write(access =>
        {
            var changed = agreement.Id is null
                ? 0
                : access.Execute($"UPDATE agreement SET {Assignments(AgreementColumns)} WHERE id = $id", Arguments(agreement));
            if (changed == 0) throw new RecordNotFoundException(Agreement.DatabaseTableName, agreement.Id);
        });

    public void SetAction(int index, bool done, long recordingID) =>
        Modify(recordingID, recording =>
        {
            if (recording.SummaryActions is not { } actions || index < 0 || index >= actions.Count) return null;
            return recording with
            {
                SummaryActions = actions.Select((action, position) => position == index ? action with { Done = done } : action).ToValueList(),
            };
        });

    public void SetSpeakerName(string? name, int number, long recordingID) =>
        Modify(recordingID, recording =>
        {
            if (recording.Speakers is not { } speakers) return null;
            var named = speakers.ToList();
            var index = named.FindIndex(speaker => speaker.Number == number);
            if (index < 0) return null;
            named[index] = named[index] with { Name = name, NamedByYou = true };
            return recording with { Speakers = named.ToValueList() };
        });

    public void SetTags(IEnumerable<string> tags, long recordingID)
    {
        var saved = tags.ToValueList();
        Modify(recordingID, recording => recording with { Tags = saved });
    }

    public void SetTranscriptStatus(TranscriptStatus status, long recordingID) =>
        Modify(recordingID, recording => status == TranscriptStatus.Pending
            ? recording with { TranscriptStatus = status }
            : recording with { TranscriptStatus = status, TranscriptJobID = null, TranscriptJobStartedAt = null, TranscriptJobPolls = 0 });

    public void SetTranscriptJob(string id, DateTimeOffset startedAt, long recordingID) =>
        Modify(recordingID, recording => recording with
        {
            TranscriptStatus = TranscriptStatus.Pending,
            TranscriptJobID = id,
            TranscriptJobStartedAt = startedAt,
            TranscriptJobPolls = 0,
        });

    public void SetTranscriptJobPolls(int polls, long recordingID) =>
        Modify(recordingID, recording => recording with { TranscriptJobPolls = polls });

    public IReadOnlyList<Recording> PendingTranscriptions() =>
        Read(access => access.Fetch("SELECT * FROM recording WHERE transcriptStatus = $status ORDER BY startedAt", ReadRecording,
            ("$status", TranscriptStatus.Pending.RawValue())));

    public IReadOnlyList<TranscriptSegment> Segments(long recordingID) =>
        Read(access => access.Fetch("SELECT * FROM transcriptSegment WHERE recordingId = $recordingId ORDER BY startTime", ReadSegment,
            ("$recordingId", recordingID)));

    public IReadOnlyList<TranscriptSearchHit> SearchTranscripts(string query, int limit = 50)
    {
        if (FTS5Pattern.MatchingAllPrefixesIn(query) is not { } pattern) return [];
        return Read(access =>
        {
            var segmentColumns = access.ColumnCount(TranscriptSegment.DatabaseTableName);
            var recordingColumns = access.ColumnCount(Core.Recording.DatabaseTableName);
            return access.Fetch(
                """
                SELECT transcriptSegment.*, recording.*,
                       snippet(transcriptSegment_ft, 0, '«', '»', '…', 12) AS snippet
                FROM transcriptSegment_ft
                JOIN transcriptSegment ON transcriptSegment.id = transcriptSegment_ft.rowid
                JOIN recording ON recording.id = transcriptSegment.recordingId
                WHERE transcriptSegment_ft MATCH $pattern
                ORDER BY rank
                LIMIT $limit
                """,
                row => new TranscriptSearchHit(
                    ReadSegment(row.Scope(0, segmentColumns)),
                    ReadRecording(row.Scope(segmentColumns, recordingColumns)),
                    row.Scope(segmentColumns + recordingColumns, 1).Text("snippet") ?? ""),
                ("$pattern", pattern), ("$limit", limit));
        });
    }
}
