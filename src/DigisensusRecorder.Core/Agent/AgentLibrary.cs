namespace DigisensusRecorder.Core;

public sealed class AgentLibrary(LibraryStore library) : IAgentLibrary
{
    public IReadOnlyList<Recording> Recordings => library.Recordings;

    public IReadOnlyDictionary<long, string> Processing => library.Processing;

    public IReadOnlySet<long> Transcribing => library.Transcribing;

    public IReadOnlySet<long> Summarizing => library.Summarizing;

    public IReadOnlyDictionary<long, string> TranscriptionErrors => library.TranscriptionErrors;

    public IReadOnlyDictionary<long, string> SummaryErrors => library.SummaryErrors;

    public Recording? Recording(long id) => library.Recording(id);

    public Recording? Recording(string fileName) => library.Recording(fileName);

    public string PathOf(Recording recording) => library.PathOf(recording);

    public IReadOnlyList<TranscriptSegment> Segments(Recording recording) => library.Segments(recording);

    public IReadOnlyList<Agreement> Agreements(Recording recording) => library.Agreements(recording);

    public IReadOnlyList<TranscriptSearchHit> SearchTranscripts(string query, int limit) => library.SearchTranscripts(query, limit);

    public TranscriptExport TranscriptExport(Recording recording) => library.TranscriptExport(recording);

    public void Transcribe(Recording recording) => _ = library.TranscribeAsync(recording);

    public void Summarize(Recording recording) => _ = library.SummarizeAsync(recording);

    public void Save(Recording recording) => library.Save(recording);
}
