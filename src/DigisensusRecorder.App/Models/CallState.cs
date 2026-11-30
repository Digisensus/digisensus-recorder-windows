using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public enum CallState
{
    Processing,
    Transcribing,
    Summarizing,
    Summarized,
    Transcribed,
    Failed,
    AudioOnly,
}

public static class CallStates
{
    public static CallState Of(Recording recording, LibraryStore library)
    {
        var id = recording.RowID;
        if (library.Processing.ContainsKey(id)) return CallState.Processing;
        if (library.Transcribing.Contains(id) || recording.TranscriptStatus == TranscriptStatus.Pending) return CallState.Transcribing;
        if (library.Summarizing.Contains(id)) return CallState.Summarizing;
        if (!string.IsNullOrEmpty(recording.SummaryShort)) return CallState.Summarized;
        if (recording.TranscriptStatus == TranscriptStatus.Done) return CallState.Transcribed;
        if (recording.TranscriptStatus == TranscriptStatus.Failed) return CallState.Failed;
        return CallState.AudioOnly;
    }
}
