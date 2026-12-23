namespace DigisensusRecorder.Core;

public sealed record CallIdentity(string Key, string Name, string? App, RecordingChoice? Usual)
{
    private const string NotInFileNames = "\\/:*?\"<>|";

    public string FileLabel => string.Concat(Name.Select(character => NotInFileNames.Contains(character) ? '-' : character));

    public AppRule Rule(RecordingChoice choice) => new(Key, Name, App, null, choice);
}
