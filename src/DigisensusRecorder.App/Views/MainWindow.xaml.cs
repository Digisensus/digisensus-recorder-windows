using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public partial class MainWindow : Window
{
    private readonly AppServices services;
    private readonly TrialPromptViewModel trialPrompt;
    private bool isOfferingLanguage;
    private bool showsTrialPrompt;
    private IInputElement? focusedBeforeTrialPrompt;
    private SettingsPage? settings;
    private PlayerModel? player;
    private CallDetailViewModel? played;

    public MainWindow(AppServices services)
    {
        this.services = services;
        Library = new LibraryViewModel(services.Library, services.Recorder, Dispatcher);
        DataContext = Library;
        InitializeComponent();
        TextDirection.Apply(this);
        SourceInitialized += (_, _) => ShareSheet.Prepare(this, services.Log);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        SidebarView.PermissionHost.Content = new PermissionStatus(services.Permissions);
        trialPrompt = new TrialPromptViewModel(Library, services.Settings, services.Shell, Dispatcher);
        TrialPromptCard.DataContext = trialPrompt;
        IsVisibleChanged += (_, _) => Appeared();
        Library.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(LibraryViewModel.TrialPrompt)) ShowTrialPrompt();
            if (change.PropertyName == nameof(LibraryViewModel.Detail)) HostPlayer();
            if (change.PropertyName is nameof(LibraryViewModel.Selection) && Library.Selection is not null) HideSettings();
        };
        services.Recorder.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(RecorderModel.IsRecording) && services.Recorder.IsRecording) HideSettings();
        };
        Library.WillTrash = Unload;
        HostPlayer();
        InputBindings.Add(new KeyBinding(new Command(services.Recorder.Toggle, () => !showsTrialPrompt), Key.R, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new Command(() => Library.OpenSettings(SettingsTab.General), () => !showsTrialPrompt), Key.OemComma, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new Command(SearchTranscript), Key.F, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new Command(() => StepThroughMatches(1)), Key.G, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new Command(() => StepThroughMatches(-1)), Key.G, ModifierKeys.Control | ModifierKeys.Shift));
        InputBindings.Add(new KeyBinding(new Command(() => StepThroughMatches(1)), Key.F3, ModifierKeys.None));
        InputBindings.Add(new KeyBinding(new Command(() => StepThroughMatches(-1)), Key.F3, ModifierKeys.Shift));
    }

    public LibraryViewModel Library { get; }

    public bool IsQuitting { get; set; }

    public bool IsPlaying => player?.IsPlaying == true;

    public bool IsOfferingLanguage
    {
        get => isOfferingLanguage;
        set
        {
            isOfferingLanguage = value;
            ShowTrialPrompt();
        }
    }

    private void Appeared()
    {
        if (IsVisible) _ = services.Account.LoadTrialOfferAsync();
        ShowTrialPrompt();
    }

    private void ShowTrialPrompt()
    {
        var prompt = Library.TrialPrompt;
        var shows = prompt is not null && IsVisible && !isOfferingLanguage;
        if (shows == showsTrialPrompt) return;
        showsTrialPrompt = shows;
        if (prompt is not null && shows)
        {
            focusedBeforeTrialPrompt = Keyboard.FocusedElement is DependencyObject focused && IsInside(this, focused) ? Keyboard.FocusedElement : null;
            TrialPromptHost.Visibility = Visibility.Visible;
            trialPrompt.Appear(prompt);
            return;
        }
        trialPrompt.Disappear();
        TrialPromptHost.Visibility = Visibility.Collapsed;
        if (focusedBeforeTrialPrompt is UIElement { IsVisible: true, IsEnabled: true } before) before.Focus();
        focusedBeforeTrialPrompt = null;
    }

    private static bool IsInside(DependencyObject container, DependencyObject element)
    {
        for (DependencyObject? current = element; current is not null; current = ParentOf(current))
        {
            if (ReferenceEquals(current, container)) return true;
        }
        return false;
    }

    private static DependencyObject? ParentOf(DependencyObject element) =>
        (element is Visual or Visual3D ? VisualTreeHelper.GetParent(element) : null) ?? LogicalTreeHelper.GetParent(element);

    protected override void OnPreviewGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnPreviewGotKeyboardFocus(e);
        if (!showsTrialPrompt || e.NewFocus is not DependencyObject wanted) return;
        if (IsInside(TrialPromptHost, wanted) || !IsInside(this, wanted)) return;
        e.Handled = true;
        if (Keyboard.FocusedElement is DependencyObject kept && IsInside(TrialPromptHost, kept)) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, TrialPromptCard.FocusFirst);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (!showsTrialPrompt || e.Key != Key.Escape) return;
        trialPrompt.Cancel();
        e.Handled = true;
    }

    public void ShowSettings(SettingsTab tab)
    {
        if (settings is null)
        {
            settings = new SettingsPage(services);
            settings.AgentAccessHost.Content = new AgentAccessView { DataContext = services.Agents };
            settings.Closed += (_, _) => HideSettings();
            SettingsHost.Content = settings;
        }
        settings.Tab = tab;
        SettingsHostFrame.Visibility = Visibility.Visible;
    }

    public void HideSettings() => SettingsHostFrame.Visibility = Visibility.Collapsed;

    private bool ShowsTranscript =>
        !showsTrialPrompt && SettingsHostFrame.Visibility != Visibility.Visible && DetailView.IsVisible && Library.Detail is { HasTranscript: true };

    private void SearchTranscript()
    {
        if (ShowsTranscript) DetailView.FocusTranscriptSearch();
    }

    private void StepThroughMatches(int by)
    {
        if (ShowsTranscript && Library.Detail is { IsSearchingTranscript: true } detail) detail.Step(by);
    }

    public void StopPlayer()
    {
        player?.Dispose();
        player = null;
    }

    private void HostPlayer()
    {
        if (played is not null) played.PropertyChanged -= DetailChanged;
        StopPlayer();
        played = Library.Detail;
        DetailView.Player.Content = null;
        if (played is not { } detail) return;

        var model = new PlayerModel(Dispatcher, services.Log);
        player = model;
        DetailView.Player.Content = new PlayerView { DataContext = model };
        detail.PropertyChanged += DetailChanged;
        detail.PlayFrom = time =>
        {
            model.Seek(time);
            if (!model.IsPlaying) model.TogglePlayback();
        };
        model.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName is nameof(PlayerModel.CurrentTime) or nameof(PlayerModel.IsPlaying))
            {
                detail.Playback(model.CurrentTime, model.IsPlaying);
            }
        };
        if (detail.IsPlayable) model.Load(detail.FilePath);
    }

    private void DetailChanged(object? sender, PropertyChangedEventArgs change)
    {
        if (change.PropertyName != nameof(CallDetailViewModel.IsPlayable) || played is not { } detail || player is not { } model) return;
        if (detail.IsPlayable) model.Load(detail.FilePath);
        else model.Unload();
    }

    private void Unload(Recording recording)
    {
        if (played?.Id == recording.Id) player?.Unload();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        Library.Detail?.Save();
        if (!IsQuitting)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnClosing(e);
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        _ = services.Library.SyncFolderAsync();
        _ = services.Recorder.RefreshDevicesAsync();
    }
}
