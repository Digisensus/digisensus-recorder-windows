using System.Windows.Input;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public sealed class AdvancedSettingsViewModel : Observable
{
    private readonly ISettingsStore settings;
    private readonly RecorderModel recorder;

    public AdvancedSettingsViewModel(ISettingsStore settings, AppVersion appVersion, IUpdateController updates, RecorderModel recorder, ILinkOpener links)
    {
        this.settings = settings;
        this.recorder = recorder;
        Updates = updates;
        Version = appVersion.Version;
        Build = $" ({appVersion.Build})";
        CheckNow = new Command(updates.CheckNow);
        InstallNow = new Command(updates.InstallNow);
        OpenStore = new Command(updates.OpenStore);
        ShowLog = new Command(() => WindowsShell.Reveal(AppPaths.Log));
        OpenDigisensus = new Command(() => links.Open("https://digisensus.com"));
        updates.PropertyChanged += (_, _) => Changed("");
        recorder.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(RecorderModel.IsRecording)) Changed(nameof(CanInstall));
        };
    }

    public IUpdateController Updates { get; }

    public string Version { get; }

    public string Build { get; }

    public ICommand CheckNow { get; }

    public ICommand InstallNow { get; }

    public ICommand OpenStore { get; }

    public ICommand ShowLog { get; }

    public ICommand OpenDigisensus { get; }

    public bool UpdatesItself => Updates.IsEnabled;

    public bool ComesFromStore => Updates.ComesFromStore;

    public bool IsLocalBuild => !Updates.IsEnabled && !Updates.ComesFromStore;

    public string StoreStatus => Updates.IsOutdated ? L.T("This version is out of date") : L.T("Updates come from the Microsoft Store");

    public string StoreAdvice => Updates.IsOutdated
        ? L.T("Update in the Microsoft Store to keep using Digisensus transcripts and summaries.")
        : L.T("Turn on app updates in Microsoft Store › Settings to always have the latest version.");

    public bool InstallsAutomatically
    {
        get => Updates.InstallsAutomatically;
        set => Updates.InstallsAutomatically = value;
    }

    public bool IncludesBetas
    {
        get => Updates.IncludesBetas;
        set => Updates.IncludesBetas = value;
    }

    public bool HasPendingUpdate => Updates.Pending is not null;

    public bool CanCheck => Updates.CanCheck;

    public bool CanInstall => !Updates.RestartWaitsForRecording;

    public string InstallLabel => Updates.Pending switch
    {
        { IsReady: true } => L.T("Restart to Update"),
        { } pending => L.T("Update to {0}…", pending.Version),
        _ => "",
    };

    public string? InstallHint => Updates.RestartWaitsForRecording ? L.T("Updates wait until the recording ends") : null;

    public string UpdateStatus => Updates.Pending switch
    {
        { IsReady: true } pending => L.T("Version {0} is ready to install", pending.Version),
        { } pending => L.T("Version {0} is available", pending.Version),
        _ => L.T("Digisensus Recorder is up to date"),
    };

    public string LastChecked => Updates.LastCheck is { } checkedAt
        ? L.T("Last checked {0}", DateText.LongDateShortTime(checkedAt))
        : L.T("Not checked yet");

    public bool SharesUsageStatistics
    {
        get => settings.GetOptionalBool(UsageStatistics.SharingKey) ?? true;
        set
        {
            settings.Set(UsageStatistics.SharingKey, value);
            Changed();
        }
    }

    public bool IntroOnNextStart
    {
        get => settings.GetBool(OnboardingFlow.OnceMoreKey);
        set
        {
            settings.Set(OnboardingFlow.OnceMoreKey, value);
            Changed();
        }
    }
}
