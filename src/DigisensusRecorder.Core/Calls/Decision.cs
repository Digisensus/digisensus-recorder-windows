namespace DigisensusRecorder.Core;

public sealed record Decision(
    string Text,
    string? Comment = null,
    Owner? ProposedBy = null,
    Owner? AgreedBy = null,
    string? Topic = null,
    double? AtSeconds = null)
{
    public string WhoDecided => (ProposedBy?.Label(), AgreedBy?.Label()) switch
    {
        ({ } proposed, { } agreed) => L.T("suggested by {0}, agreed by {1}", proposed, agreed),
        ({ } proposed, null) => L.T("suggested by {0}", proposed),
        (null, { } agreed) => L.T("agreed by {0}", agreed),
        _ => "",
    };

    public string Markdown =>
        "- " + Text + (Comment is null ? "" : $" ({Comment})") + (WhoDecided.Length == 0 ? "" : $", {WhoDecided}");

    public IReadOnlyDictionary<string, object?> JsonObject => JsonText.WithoutNulls(
        ("text", Text), ("comment", Comment), ("proposed_by", ProposedBy?.RawValue()),
        ("agreed_by", AgreedBy?.RawValue()), ("topic", Topic), ("at", AtSeconds));
}
