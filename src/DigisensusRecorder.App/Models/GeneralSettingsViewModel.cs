using System.Globalization;
using System.Windows.Input;
using System.Windows.Threading;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public sealed class GeneralSettingsViewModel : Observable
{
    private readonly LibraryStore library;
    private readonly AppLanguageSettings language;
    private string appLanguage;

    public GeneralSettingsViewModel(
        RecorderModel recorder, LibraryStore library, AppLanguageSettings language, Permissions permissions, Action relaunch,
        Dispatcher dispatcher)
    {
        this.library = library;
        this.language = language;
        Recorder = recorder;
        AppRules = new AppRulesViewModel(recorder.Rules);
        Permissions = permissions;
        appLanguage = language.Chosen;
        AppLanguages =
        [
            PopUpEntry.Item("", L.T("Same as Windows")),
            PopUpEntry.Separator,
            .. AppLanguage.ByNativeName.Select(code => PopUpEntry.Item(code, AppLanguage.NativeName(code))),
        ];
        RestartNow = new Command(relaunch);
        ShowFolder = new Command(recorder.RevealFolder);
        FixPermission = new Command(permissions.FixMissing);
        library.Changed += () => dispatcher.BeginInvoke(() => Changed(nameof(StorageSummary)));
        recorder.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(RecorderModel.IsRecording)) ChangedAll(nameof(RestartNote), nameof(RecordingNote));
        };
    }

    public RecorderModel Recorder { get; }

    public AppRulesViewModel AppRules { get; }

    public Permissions Permissions { get; }

    public IReadOnlyList<PopUpEntry> AppLanguages { get; }

    public ICommand RestartNow { get; }

    public ICommand ShowFolder { get; }

    public ICommand FixPermission { get; }

    public string? ChosenLanguage
    {
        get => appLanguage;
        set
        {
            if (value is null || !Set(ref appLanguage, value)) return;
            language.Apply(value);
            Changed(nameof(NeedsRestart));
        }
    }

    public bool NeedsRestart => language.Shown(appLanguage) != language.InUse;

    public string RestartNote => Recorder.IsRecording ? L.T("Available when the recording ends.") : "";

    public string RecordingNote => Recorder.IsRecording ? L.T("These can be changed after this recording.") : "";

    public string Folder => Recorder.Folder;

    public string StorageSummary
    {
        get
        {
            var recordings = library.Recordings;
            var size = FileSize(recordings.Sum(recording => recording.SizeBytes));
            return L.T("Ogg Opus, under 11 MB per hour") + " · " + L.T("{0} recordings", recordings.Count) + ", " + size;
        }
    }

    public void Appeared()
    {
        _ = Recorder.RefreshDevicesAsync();
        Permissions.Refresh();
    }

    public static string FileSize(long bytes)
    {
        var culture = CultureInfo.CurrentCulture;
        return bytes switch
        {
            < 1_000 => L.T("{0} bytes", bytes),
            < 1_000_000 => (bytes / 1e3).ToString("F0", culture) + " kB",
            < 1_000_000_000 => (bytes / 1e6).ToString("F1", culture) + " MB",
            _ => (bytes / 1e9).ToString("F2", culture) + " GB",
        };
    }
}
