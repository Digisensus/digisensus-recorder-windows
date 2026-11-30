namespace DigisensusRecorder.Localize;

public sealed record CatalogText(string Other, IReadOnlyDictionary<string, string>? Plural = null)
{
    public IEnumerable<string> Texts => Plural?.Values ?? [Other];

    public CatalogText Converted(Func<string, string> convert) =>
        new(convert(Other), Plural?.ToDictionary(form => form.Key, form => convert(form.Value)));
}
