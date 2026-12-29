using System.Globalization;

namespace DigisensusRecorder.Core;

public enum TranscriptStatus
{
    None,
    Pending,
    Done,
    Failed,
}

public static class TranscriptStatusExtensions
{
    public static string RawValue(this TranscriptStatus status) => status switch
    {
        TranscriptStatus.Pending => "pending",
        TranscriptStatus.Done => "done",
        TranscriptStatus.Failed => "failed",
        _ => "none",
    };

    public static TranscriptStatus? FromRawValue(string? rawValue) => rawValue switch
    {
        "none" => TranscriptStatus.None,
        "pending" => TranscriptStatus.Pending,
        "done" => TranscriptStatus.Done,
        "failed" => TranscriptStatus.Failed,
        _ => null,
    };
}

public enum SubmissionStatus
{
    None,
    Pending,
    Done,
    Failed,
}

public static class SubmissionStatusExtensions
{
    public static string RawValue(this SubmissionStatus status) => status switch
    {
        SubmissionStatus.Pending => "pending",
        SubmissionStatus.Done => "done",
        SubmissionStatus.Failed => "failed",
        _ => "none",
    };

    public static SubmissionStatus? FromRawValue(string? rawValue) => rawValue switch
    {
        "none" => SubmissionStatus.None,
        "pending" => SubmissionStatus.Pending,
        "done" => SubmissionStatus.Done,
        "failed" => SubmissionStatus.Failed,
        _ => null,
    };
}

public sealed record Recording
{
    public const string DatabaseTableName = "recording";

    public long? Id { get; init; }
    public required string FileName { get; init; }
    public required DateTimeOffset StartedAt { get; init; }
    public double? Duration { get; init; }
    public string? SourceLabel { get; init; }
    public string? SourceBundleID { get; init; }
    public bool AutoStarted { get; init; }
    public required string Format { get; init; }
    public long SizeBytes { get; init; }
    public string? Title { get; init; }
    public string? Notes { get; init; }
    public TranscriptStatus TranscriptStatus { get; init; }
    public string? TranscriptLanguage { get; init; }
    public string? TranscriptModel { get; init; }
    public bool FileMissing { get; init; }
    public string? SummaryShort { get; init; }
    public string? SummaryLong { get; init; }
    public string? SummaryModel { get; init; }
    public string? SummaryTopic { get; init; }
    public ValueList<string>? SummaryPoints { get; init; }
    public ValueList<Decision>? SummaryDecisions { get; init; }
    public ValueList<ActionItem>? SummaryActions { get; init; }
    public ValueList<Speaker>? Speakers { get; init; }
    public ValueList<string> Tags { get; init; } = [];
    public string? TranscriptJobID { get; init; }
    public DateTimeOffset? TranscriptJobStartedAt { get; init; }
    public int TranscriptJobPolls { get; init; }
    public SubmissionStatus SubmissionStatus { get; init; }
    public DateTimeOffset? SubmittedAt { get; init; }
    public string? SubmissionError { get; init; }
    public string? SubmissionKey { get; init; }

    public long RowID => Id ?? -1;

    public bool LacksTranscript => !FileMissing && TranscriptStatus is TranscriptStatus.None or TranscriptStatus.Failed;

    public string ChannelName => ChannelNameFor(SourceLabel);

    public static string ChannelNameFor(string? sourceLabel) => sourceLabel switch
    {
        null => L.T("Recording"),
        "Phone" => L.T("Phone call"),
        "Meet" => L.T("Google Meet call"),
        _ => L.T("{0} call", sourceLabel),
    };

    public string SourceKey => SourceLabel ?? "Manual";

    public static string SourceTitle(string key) => key switch
    {
        "Manual" => L.T("Manual"),
        "Phone" => L.T("Phone"),
        _ => key,
    };

    public bool IsPhoneCall => SourceLabel == "Phone";

    public string Heading =>
        !string.IsNullOrEmpty(Title) ? Title : !string.IsNullOrEmpty(SummaryTopic) ? SummaryTopic : ChannelName;

    public string TitleOrChannel => !string.IsNullOrEmpty(Title) ? Title : ChannelName;

    public string DurationShort => Duration is { } duration ? MinutesText(duration) : "–";

    public static string MinutesText(double seconds)
    {
        var minutes = Math.Max(1, (long)Math.Round(seconds / 60, MidpointRounding.AwayFromZero));
        var (hours, rest) = (minutes / 60, minutes % 60);
        if (hours == 0) return L.T("{0} min", rest);
        return rest == 0 ? L.T("{0} hr", hours) : L.T("{0} hr, {1} min", hours, rest);
    }

    public string DurationText =>
        Duration is { } duration ? Clock.Text(Math.Round(duration, MidpointRounding.AwayFromZero)) : "–";

    public string Origin => L.T("From the call “{0}” on {1}, recorded with Digisensus Recorder.",
        Heading, DateText.LongDateShortTime(StartedAt));

    public Speaker? SpeakerOf(TranscriptSegment segment)
    {
        if (segment.Channel != TranscriptChannel.Them || segment.Speaker is not { } number) return null;
        return Speakers?.FirstOrDefault(speaker => speaker.Number == number);
    }

    public string? SpeakerLabel(TranscriptSegment segment, bool localized)
    {
        if (SpeakerOf(segment) is not { } speaker) return null;
        if (speaker.Name is { } name) return name;
        if (Speakers is not { Count: > 1 }) return null;
        return localized
            ? L.T("Speaker {0}", speaker.Number + 1)
            : string.Create(CultureInfo.InvariantCulture, $"Speaker {speaker.Number + 1}");
    }

    public string ExportLabel(TranscriptSegment segment, bool localized)
    {
        if (SpeakerLabel(segment, localized) is { } label) return label;
        return (segment.Channel, localized) switch
        {
            (TranscriptChannel.Me, true) => L.T("Me"),
            (TranscriptChannel.Me, false) => "Me",
            (_, true) => L.T("Them"),
            _ => "Them",
        };
    }

    public int? SpeakerNumber(string forLabel)
    {
        if (Speakers is not { } speakers) return null;
        var label = forLabel.TrimWhitespaces().Lowercased();
        if (label == "them") return speakers.Count == 1 ? speakers[0].Number : null;
        const string prefix = "speaker ";
        if (!label.StartsWith(prefix, StringComparison.Ordinal) || Strings.Integer(label[prefix.Length..]) is not { } shown) return null;
        return speakers.Any(speaker => speaker.Number == shown - 1) ? (int)(shown - 1) : null;
    }
}
