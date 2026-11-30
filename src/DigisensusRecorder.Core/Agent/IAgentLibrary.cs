namespace DigisensusRecorder.Core;

public interface IAgentLibrary
{
    IReadOnlyList<Recording> Recordings { get; }

    IReadOnlyDictionary<long, string> Processing { get; }

    IReadOnlySet<long> Transcribing { get; }

    IReadOnlySet<long> Summarizing { get; }

    IReadOnlyDictionary<long, string> TranscriptionErrors { get; }

    IReadOnlyDictionary<long, string> SummaryErrors { get; }

    Recording? Recording(long id);

    Recording? Recording(string fileName);

    string PathOf(Recording recording);

    IReadOnlyList<TranscriptSegment> Segments(Recording recording);

    IReadOnlyList<Agreement> Agreements(Recording recording);

    IReadOnlyList<TranscriptSearchHit> SearchTranscripts(string query, int limit);

    TranscriptExport TranscriptExport(Recording recording);

    void Transcribe(Recording recording);

    void Summarize(Recording recording);

    void Save(Recording recording);
}
