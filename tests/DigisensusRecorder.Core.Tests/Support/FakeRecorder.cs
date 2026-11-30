namespace DigisensusRecorder.Core.Tests;

internal sealed class FakeRecorder : IAgentRecorder
{
    public bool IsRecording { get; set; }

    public bool IsBusy { get; set; }

    public TimeSpan Elapsed { get; set; }

    public bool AutoRecord { get; set; }

    public float AppLevel { get; set; }

    public float MicLevel { get; set; }

    public string? AutoStatus { get; set; }

    public string? Message { get; set; }

    public string? LastFile { get; set; }

    public bool StartSucceeds { get; set; } = true;

    public string? MessageWhenStartFails { get; set; }

    public string? FileWhenStopped { get; set; }

    public List<(string Client, string? Source)> Started { get; } = [];

    public int Stops { get; private set; }

    public Task<bool> StartForAgent(string client, string? source)
    {
        Started.Add((client, source));
        IsRecording = StartSucceeds;
        if (!StartSucceeds) Message = MessageWhenStartFails;
        return Task.FromResult(IsRecording);
    }

    public Task StopAsync()
    {
        Stops++;
        IsRecording = false;
        LastFile = FileWhenStopped;
        return Task.CompletedTask;
    }
}

internal sealed class WatchedLibrary(IAgentLibrary inner) : IAgentLibrary
{
    public List<long> Transcribed { get; } = [];

    public List<long> Summarized { get; } = [];

    public IReadOnlyList<Recording> Recordings => inner.Recordings;

    public IReadOnlyDictionary<long, string> Processing => inner.Processing;

    public IReadOnlySet<long> Transcribing => inner.Transcribing;

    public IReadOnlySet<long> Summarizing => inner.Summarizing;

    public IReadOnlyDictionary<long, string> TranscriptionErrors => inner.TranscriptionErrors;

    public IReadOnlyDictionary<long, string> SummaryErrors => inner.SummaryErrors;

    public Recording? Recording(long id) => inner.Recording(id);

    public Recording? Recording(string fileName) => inner.Recording(fileName);

    public string PathOf(Recording recording) => inner.PathOf(recording);

    public IReadOnlyList<TranscriptSegment> Segments(Recording recording) => inner.Segments(recording);

    public IReadOnlyList<Agreement> Agreements(Recording recording) => inner.Agreements(recording);

    public IReadOnlyList<TranscriptSearchHit> SearchTranscripts(string query, int limit) => inner.SearchTranscripts(query, limit);

    public TranscriptExport TranscriptExport(Recording recording) => inner.TranscriptExport(recording);

    public void Transcribe(Recording recording) => Transcribed.Add(recording.RowID);

    public void Summarize(Recording recording) => Summarized.Add(recording.RowID);

    public void Save(Recording recording) => inner.Save(recording);
}
