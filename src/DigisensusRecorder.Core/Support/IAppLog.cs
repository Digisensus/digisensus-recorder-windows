namespace DigisensusRecorder.Core;

public interface IAppLog
{
    void Write(string message);
}

public sealed class NoLog : IAppLog
{
    public static readonly NoLog Instance = new();

    public void Write(string message)
    {
    }
}
