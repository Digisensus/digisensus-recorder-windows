namespace DigisensusRecorder.Core;

public sealed record ActionItem(
    string Text,
    Owner? Owner = null,
    string? Due = null,
    string? DueDate = null,
    string? Topic = null,
    double? AtSeconds = null,
    bool Done = false)
{
    public string Details => string.Join(", ", new[] { Owner?.Label(), Due }.Where(part => part is not null));

    public string Markdown => $"- [{(Done ? "x" : " ")}] " + Text + (Details.Length == 0 ? "" : $" ({Details})");

    public IReadOnlyDictionary<string, object?> JsonObject => JsonText.WithoutNulls(
        ("text", Text), ("owner", Owner?.RawValue()), ("due", Due), ("due_date", DueDate),
        ("topic", Topic), ("at", AtSeconds), ("done", Done));

    public string Notes(Recording recording) =>
        string.Join("\n", new[] { recording.Origin }.Concat(Due is null ? [] : [L.T("Due {0}.", Due)]));
}
