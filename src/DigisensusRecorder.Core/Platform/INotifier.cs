namespace DigisensusRecorder.Core;

public interface INotifier
{
    void Notify(string title, string body, Action? opened = null);
}

public sealed class NoNotifier : INotifier
{
    public static readonly NoNotifier Instance = new();

    public void Notify(string title, string body, Action? opened = null)
    {
    }
}
