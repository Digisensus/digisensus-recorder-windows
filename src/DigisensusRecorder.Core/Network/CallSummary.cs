namespace DigisensusRecorder.Core;

public sealed record CallSummary(string Headline, string Summary)
{
    public string? Topic { get; init; }
    public ValueList<Decision> Decisions { get; init; } = [];
    public ValueList<ActionItem> Actions { get; init; } = [];
    public ValueList<string> Tags { get; init; } = [];
    public ValueList<Agreement> Agreements { get; init; } = [];
    public IReadOnlyDictionary<string, string> SpeakerNames { get; init; } = new Dictionary<string, string>();
}
