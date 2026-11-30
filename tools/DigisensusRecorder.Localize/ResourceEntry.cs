namespace DigisensusRecorder.Localize;

public sealed record ResourceEntry(IReadOnlyList<KeyValuePair<string, CatalogText>> ByArgumentKinds)
{
    public CatalogText First => ByArgumentKinds[0].Value;
}
