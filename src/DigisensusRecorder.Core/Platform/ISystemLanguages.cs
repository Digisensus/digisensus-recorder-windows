namespace DigisensusRecorder.Core;

public interface ISystemLanguages
{
    IReadOnlyList<string> PreferredLanguages { get; }
}
