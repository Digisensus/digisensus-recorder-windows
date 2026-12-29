using System.Windows.Threading;

namespace DigisensusRecorder.App;

public sealed class SettingsViewModel : Observable
{
    private SettingsTab tab = SettingsTab.General;
    private bool isShown;

    public SettingsViewModel(AppServices services, Action relaunch, Dispatcher dispatcher)
    {
        General = new GeneralSettingsViewModel(
            services.Recorder, services.Library, services.Language, services.Permissions, relaunch, dispatcher);
        AI = new AISettingsViewModel(
            services.Library, services.Settings, services.Language, services.Http, services.Version, services.Shell, dispatcher);
        Submission = new SubmissionSettingsViewModel(services.Library.AI);
        Advanced = new AdvancedSettingsViewModel(services.Settings, services.Version, services.Updates, services.Recorder, services.Shell);
        License = new LicenseSettingsViewModel(services.Version, services.Shell);
        AI.PropertyChanged += (_, _) => ActivateOwnServices();
    }

    public GeneralSettingsViewModel General { get; }

    public AISettingsViewModel AI { get; }

    public SubmissionSettingsViewModel Submission { get; }

    public AdvancedSettingsViewModel Advanced { get; }

    public LicenseSettingsViewModel License { get; }

    public SettingsTab Tab
    {
        get => tab;
        set
        {
            if (Set(ref tab, value)) Appeared();
        }
    }

    public bool IsShown
    {
        get => isShown;
        set
        {
            if (Set(ref isShown, value)) Appeared();
        }
    }

    private void ActivateOwnServices()
    {
        var showsOwnService = IsShown && Tab == SettingsTab.AI && AI.IsOwn;
        AI.Transcription.IsActive = showsOwnService;
        AI.Summary.IsActive = showsOwnService;
    }

    private void Appeared()
    {
        ActivateOwnServices();
        if (IsShown && Tab == SettingsTab.General) General.Appeared();
        if (IsShown && Tab == SettingsTab.AI) AI.Account.RefreshReferral();
    }
}
