using System.Windows.Threading;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public sealed class Permissions : Observable
{
    public enum Kind
    {
        Microphone,
    }

    private static readonly bool Demo = Environment.GetEnvironmentVariable("DSREC_DEMO") is not null;

    private readonly ILinkOpener links;
    private DispatcherTimer? poll;
    private bool microphone;

    public Permissions(ILinkOpener links)
    {
        this.links = links;
        Refresh();
    }

    public static IReadOnlyList<Kind> AllCases { get; } = [Kind.Microphone];

    public bool Microphone
    {
        get => microphone;
        private set
        {
            if (Set(ref microphone, value)) ChangedAll(nameof(RequiredGranted), nameof(Missing), nameof(AllAllowed), nameof(FixLabel));
        }
    }

    public bool RequiredGranted => Microphone;

    public bool RequiredAsked => true;

    public IReadOnlyList<Kind> Missing => [.. AllCases.Where(kind => !IsGranted(kind))];

    public bool AllAllowed => Missing.Count == 0;

    public string MicrophoneName => Name(Kind.Microphone);

    public string FixLabel =>
        Missing.Count == 0 ? "" : IsRequired(Missing[0]) ? L.T("Fix {0}…", Name(Missing[0])) : L.T("Set Up {0}…", Name(Missing[0]));

    public static string Name(Kind kind) => L.T("Microphone");

    public static bool IsRequired(Kind kind) => kind == Kind.Microphone;

    public bool IsGranted(Kind kind) => Microphone;

    public bool WasAsked(Kind kind) => true;

    public void Refresh() => Microphone = Demo || MicrophoneAccess.IsAllowed;

    public void StartWatching()
    {
        if (poll is not null) return;
        poll = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => Refresh(), Dispatcher.CurrentDispatcher);
    }

    public void StopWatching()
    {
        poll?.Stop();
        poll = null;
    }

    public void FixMissing()
    {
        if (Missing.Count > 0) Request(Missing[0]);
    }

    public void Request(Kind kind) => OpenSettings(kind);

    public void OpenSettings(Kind kind) => links.Open(MicrophoneAccess.SettingsPage);
}
