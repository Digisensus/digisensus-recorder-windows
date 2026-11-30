namespace DigisensusRecorder.Core;

public enum TranscriptChannel
{
    Them = 0,
    Me = 1,
}

public sealed record TranscriptSegment
{
    public const string DatabaseTableName = "transcriptSegment";

    public long? Id { get; init; }
    public required long RecordingId { get; init; }
    public required TranscriptChannel Channel { get; init; }
    public int? Speaker { get; init; }
    public required double StartTime { get; init; }
    public required double EndTime { get; init; }
    public required string Text { get; init; }
}
