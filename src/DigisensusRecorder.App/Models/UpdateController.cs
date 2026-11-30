using System.ComponentModel;

namespace DigisensusRecorder.App;

public sealed record PendingUpdate(string Version, bool IsReady);

public interface IUpdateController : INotifyPropertyChanged
{
    bool IsEnabled { get; }

    bool ComesFromStore { get; }

    bool IsOutdated { get; }

    bool InstallsAutomatically { get; set; }

    bool IncludesBetas { get; set; }

    PendingUpdate? Pending { get; }

    DateTimeOffset? LastCheck { get; }

    bool CanCheck { get; }

    bool RestartWaitsForRecording { get; }

    void CheckNow();

    void InstallNow();

    void OpenStore();
}

public sealed class NoUpdateController : Observable, IUpdateController
{
    public bool IsEnabled => false;

    public bool ComesFromStore => false;

    public bool IsOutdated => false;

    public bool InstallsAutomatically { get; set; }

    public bool IncludesBetas { get; set; }

    public PendingUpdate? Pending => null;

    public DateTimeOffset? LastCheck => null;

    public bool CanCheck => false;

    public bool RestartWaitsForRecording => false;

    public void CheckNow()
    {
    }

    public void InstallNow()
    {
    }

    public void OpenStore()
    {
    }
}
