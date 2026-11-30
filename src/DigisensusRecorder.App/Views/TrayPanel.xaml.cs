using System.Windows;
using System.Windows.Controls;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public partial class TrayPanel : Window
{
    private readonly LibraryViewModel library;
    private readonly MessageCenter messages;
    private readonly IUpdateController updates;
    private readonly Action openApp;
    private readonly Action<long> openCall;
    private readonly Action openSettings;
    private readonly Action openMessages;
    private readonly Action quit;
    private long closedAt = -ReopensAfter;

    private const long ReopensAfter = 500;

    public TrayPanel(LibraryViewModel library, MessageCenter messages, IUpdateController updates, Action openApp, Action<long> openCall,
        Action openSettings, Action openMessages, Action quit)
    {
        this.library = library;
        this.messages = messages;
        this.updates = updates;
        this.openApp = openApp;
        this.openCall = openCall;
        this.openSettings = openSettings;
        this.openMessages = openMessages;
        this.quit = quit;
        DataContext = library;
        InitializeComponent();
        TextDirection.Apply(this);
        library.Recorder.PropertyChanged += (_, change) =>
        {
            if (IsVisible && change.PropertyName is nameof(RecorderModel.Message) or nameof(RecorderModel.AutoStatus)) ShowStatus();
            if (IsVisible && change.PropertyName == nameof(RecorderModel.IsRecording)) ShowUpdates();
        };
        updates.PropertyChanged += (_, _) =>
        {
            if (IsVisible) ShowUpdates();
        };
        library.Library.Changed += () => Dispatcher.BeginInvoke(() =>
        {
            if (IsVisible) ShowRecent();
        });
    }

    public bool ClosedJustNow => Environment.TickCount64 - closedAt < ReopensAfter;

    public void ShowNear(double pointerOnScreen)
    {
        _ = library.Recorder.RefreshDevicesAsync();
        ShowStatus();
        ShowRecent();
        ShowUpdates();
        ShowMessagesRow();
        Opacity = 0;
        Show();
        UpdateLayout();
        var area = SystemParameters.WorkArea;
        var fromDevice = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice ?? System.Windows.Media.Matrix.Identity;
        var pointer = fromDevice.Transform(new Point(pointerOnScreen, 0)).X;
        Left = Math.Clamp(pointer - ActualWidth / 2, area.Left, area.Right - ActualWidth);
        Top = Math.Max(area.Top, area.Bottom - ActualHeight);
        Opacity = 1;
        Activate();
    }

    private void Deactivate(object? sender, EventArgs e)
    {
        closedAt = Environment.TickCount64;
        Hide();
    }

    private void ShowStatus()
    {
        var recorder = library.Recorder;
        var text = recorder.Message ?? recorder.AutoStatus;
        Status.Text = text ?? "";
        Status.Foreground = Palette.Brush(recorder.Message is null ? "Tertiary" : "RecordInk");
        Status.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ShowUpdates()
    {
        OutdatedCard.Visibility = updates.ComesFromStore && updates.IsOutdated ? Visibility.Visible : Visibility.Collapsed;
        var pending = updates.Pending;
        UpdateCard.Visibility = pending is null ? Visibility.Collapsed : Visibility.Visible;
        if (pending is null) return;
        UpdateTitle.Text = pending.IsReady ? L.T("Version {0} is ready", pending.Version) : L.T("Version {0} is available", pending.Version);
        UpdateButton.Content = pending.IsReady ? L.T("Restart to Update") : L.T("Update…");
        UpdateButton.IsEnabled = !library.Recorder.IsRecording;
        UpdateButton.ToolTip = library.Recorder.IsRecording ? L.T("Updates wait until the recording ends") : null;
    }

    private void OpenStore(object sender, RoutedEventArgs e)
    {
        Hide();
        updates.OpenStore();
    }

    private void InstallUpdate(object sender, RoutedEventArgs e) => updates.InstallNow();

    private void ShowMessagesRow()
    {
        var latest = messages.Messages.FirstOrDefault();
        MessagesRow.Visibility = latest is null ? Visibility.Collapsed : Visibility.Visible;
        if (latest is null) return;
        var unread = messages.UnreadCount;
        MessagesCaption.Text = unread > 0 ? L.T("New from Digisensus") : L.T("Messages");
        MessagesTitle.Text = latest.Title;
        UnreadBadge.Visibility = unread > 0 ? Visibility.Visible : Visibility.Collapsed;
        UnreadCount.Text = unread.ToString(System.Globalization.CultureInfo.CurrentCulture);
    }

    private void ShowRecent()
    {
        var recordings = library.Library.Recordings.Take(3).ToList();
        NoRecent.Visibility = recordings.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Recent.Children.Clear();
        foreach (var recording in recordings)
        {
            var (line, ink, italic) = CallStates.Of(recording, library.Library) switch
            {
                CallState.Summarized => (recording.SummaryShort ?? "", "Ink", false),
                CallState.Processing => (L.T("Processing…"), "Tertiary", true),
                CallState.Transcribing => (L.T("Transcribing…"), "You", true),
                CallState.Summarizing => (L.T("Summarizing…"), "You", true),
                CallState.Transcribed => (L.T("Transcript ready"), "Tertiary", true),
                CallState.Failed => (L.T("Transcription failed"), "RecordInk", true),
                _ => (L.T("Not transcribed"), "Tertiary", true),
            };
            var top = new DockPanel();
            var when = new TextBlock
            {
                Text = $"{DayText.Short(recording.StartedAt)} · {recording.DurationShort}",
                FontSize = 12,
                Foreground = Palette.Brush("Tertiary"),
                Margin = new Thickness(8, 0, 0, 0),
            };
            DockPanel.SetDock(when, Dock.Right);
            top.Children.Add(when);
            top.Children.Add(new TextBlock { Text = recording.TitleOrChannel, FontSize = 13, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis });
            var body = new StackPanel { Margin = new Thickness(8) };
            body.Children.Add(top);
            body.Children.Add(new TextBlock
            {
                Text = line,
                FontSize = 12,
                Foreground = Palette.Brush(ink),
                FontStyle = italic ? FontStyles.Italic : FontStyles.Normal,
                Opacity = italic ? 1 : 0.8,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 3, 0, 0),
            });
            var row = new Button { Style = (Style)FindResource("RowButton"), Content = body };
            var id = recording.RowID;
            row.Click += (_, _) =>
            {
                Hide();
                openCall(id);
            };
            row.ContextMenu = RecordingMenu.Build(library, recording);
            Recent.Children.Add(row);
        }
    }

    private void ToggleRecording(object sender, RoutedEventArgs e) => library.Recorder.Toggle();

    private void ShowSettings(object sender, RoutedEventArgs e)
    {
        Hide();
        openSettings();
    }

    private void ShowMessages(object sender, RoutedEventArgs e)
    {
        Hide();
        openMessages();
    }

    private void OpenApp(object sender, RoutedEventArgs e)
    {
        Hide();
        openApp();
    }

    private void QuitApp(object sender, RoutedEventArgs e) => quit();
}
