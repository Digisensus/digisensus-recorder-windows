namespace DigisensusRecorder.Localize;

public sealed record SourceString(string? Text, string File, int Line)
{
    public string Place => $"{File}:{Line}";
}
