namespace DigisensusRecorder.Core;

internal sealed class Translation
{
    private readonly string?[]? forms;
    private readonly (string Kinds, Translation Text)[]? byArgumentKinds;

    public Translation(string other, string?[]? forms = null)
    {
        Other = other;
        this.forms = forms;
    }

    public Translation((string Kinds, Translation Text)[] byArgumentKinds)
    {
        Other = byArgumentKinds[0].Text.Other;
        forms = byArgumentKinds[0].Text.forms;
        this.byArgumentKinds = byArgumentKinds;
    }

    public string Other { get; }

    public bool IsPlural => forms is not null;

    public IEnumerable<string> Texts =>
        byArgumentKinds?.SelectMany(variant => variant.Text.Texts) ?? forms?.OfType<string>() ?? [Other];

    public string For(PluralCategory category) => forms?[(int)category] ?? Other;

    public Translation For(object?[] arguments)
    {
        if (byArgumentKinds is null) return this;
        var kinds = string.Join(' ', arguments.Select(Kind));
        foreach (var variant in byArgumentKinds)
        {
            if (variant.Kinds == kinds) return variant.Text;
        }
        return byArgumentKinds[0].Text;
    }

    private static string Kind(object? argument) => argument switch
    {
        sbyte or byte or short or ushort or int or uint or long or ulong => "integer",
        float or double or decimal => "decimal",
        _ => "text",
    };
}
