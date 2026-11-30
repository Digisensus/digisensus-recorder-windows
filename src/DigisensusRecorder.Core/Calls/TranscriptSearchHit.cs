namespace DigisensusRecorder.Core;

public sealed record TranscriptSearchHit(TranscriptSegment Segment, Recording Recording, string Snippet)
{
    public long Id => Segment.Id ?? 0;
}
