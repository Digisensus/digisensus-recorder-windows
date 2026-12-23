using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using DigisensusRecorder.Capture;
using DigisensusRecorder.Core;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace DigisensusRecorder.App;

public partial class RecorderApplication : Application
{
    private readonly BannerPresenter banner = new();
    private readonly CancellationTokenSource running = new();
    private readonly JsonFileSettingsStore settings = new(AppPaths.Settings);
    private readonly WindowsMachine machine = new();
    private readonly AppLanguageSettings language;
    private const string WindowBeforeUpdateKey = "windowBeforeUpdate";
    private const string WindowWasActive = "active";
    private const string WindowWasShown = "shown";
    private static readonly TimeSpan LongestPauseWhileInUse = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan SettleAfterWake = TimeSpan.FromSeconds(10);

    private OnlyCopy? onlyCopy;
    private AppServices? services;
    private MainWindow? window;
    private MessagesWindow? messagesWindow;
    private TrayPanel? panel;
    private TrayIcon? tray;

    public RecorderApplication()
    {
        language = new AppLanguageSettings(settings, machine);
        L.Use(language);
        TextDirection.Use(language.InUse);
        var formats = AppLanguage.FormattingCulture(language.InUse, CultureInfo.CurrentCulture);
        CultureInfo.DefaultThreadCurrentCulture = formats;
        CultureInfo.CurrentCulture = formats;
    }

    public ISettingsStore Settings => settings;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        onlyCopy = OnlyCopy.Claim(() => Dispatcher.BeginInvoke(ShowForAnotherLaunch));
        if (onlyCopy is null)
        {
            if (!StartsHidden(e.Args)) OnlyCopy.AskTheRunningCopyToShow();
            Shutdown();
            return;
        }
        DispatcherUnhandledException += Report;
        Palette.Follow(this);
        services = new AppServices(Dispatcher, settings, machine, language);
        window = new MainWindow(services);
        panel = new TrayPanel(window.Library, services.Messages, services.Updates, OpenMainWindow, OpenCall, () => OpenSettings(SettingsTab.General),
            () => OpenMessages(), Quit);
        tray = new TrayIcon(services.Recorder, services.Messages, services.Updates, ShowPanel, OpenMainWindow, () => OpenMessages(), Quit);
        services.Recorder.Notifier = tray;
        if (services.Updates is WindowsUpdateController updates) updates.AppInUse = IsInUse;
        window.Library.OpenSettings = OpenSettings;
        services.Recorder.PropertyChanged += RecorderChanged;
        services.Messages.Announced += announced => Dispatcher.BeginInvoke(() => Announce(announced));
        SystemEvents.PowerModeChanged += PowerChanged;
        AnnounceUpdate();
        ShowFirstWindow(e.Args);
        WatchFreeCalls();
        _ = services.StartAsync();
        _ = services.Messages.RunAsync(running.Token);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.PowerModeChanged -= PowerChanged;
        running.Cancel();
        window?.StopPlayer();
        tray?.Dispose();
        services?.Recorder.StopBeforeQuit();
        services?.Dispose();
        onlyCopy?.Dispose();
        base.OnExit(e);
    }

    public void OpenMainWindow() => OpenMainWindow(activate: true);

    private void OpenMainWindow(bool activate)
    {
        if (window is null) return;
        window.ShowActivated = activate;
        window.Show();
        window.ShowActivated = true;
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        if (activate) window.Activate();
    }

    private void ShowForAnotherLaunch()
    {
        if (onboardingWindow is { } walkthrough) walkthrough.Activate();
        else OpenMainWindow();
    }

    private static bool StartsHidden(IReadOnlyList<string> arguments) =>
        LoginItem.WasUsed(arguments) || AppLaunch.Has(arguments, AppLaunch.Hidden) || AppLaunch.Has(arguments, AppLaunch.AfterUpdate);

    private bool IsInUse() =>
        window is { } main && (main.IsPlaying
            || (Windows.OfType<Window>().Any(open => open.IsActive) && UserActivity.Idle < LongestPauseWhileInUse));

    public void RememberWindowForUpdate()
    {
        if (window is { IsVisible: true } shown) Settings.Set(WindowBeforeUpdateKey, shown.IsActive ? WindowWasActive : WindowWasShown);
        else Settings.Remove(WindowBeforeUpdateKey);
    }

    private void RestoreWindowAfterUpdate()
    {
        var before = Settings.GetString(WindowBeforeUpdateKey);
        Settings.Remove(WindowBeforeUpdateKey);
        if (before is WindowWasActive or WindowWasShown) OpenMainWindow(activate: before == WindowWasActive);
    }

    public void OpenCall(long id)
    {
        window?.Library.Focus(id);
        OpenMainWindow();
    }

    public void OpenSettings(SettingsTab tab)
    {
        window?.ShowSettings(tab);
        OpenMainWindow();
    }

    public void OpenMessages(long? id = null)
    {
        if (services is null) return;
        messagesWindow ??= new MessagesWindow(services.Messages, services.Shell);
        messagesWindow.Select(id);
        messagesWindow.Show();
        if (messagesWindow.WindowState == WindowState.Minimized) messagesWindow.WindowState = WindowState.Normal;
        messagesWindow.Activate();
    }

    private void ShowPanel()
    {
        if (panel is null) return;
        if (panel.IsVisible)
        {
            panel.Hide();
            return;
        }
        if (!panel.ClosedJustNow) panel.ShowNear(Forms.Cursor.Position.X);
    }

    public void QuitForUpdate() => Quit();

    private void Quit()
    {
        if (window is not null) window.IsQuitting = true;
        if (messagesWindow is not null) messagesWindow.IsQuitting = true;
        Shutdown();
    }

    private void RecorderChanged(object? sender, PropertyChangedEventArgs change)
    {
        var recorder = services!.Recorder;
        if (change.PropertyName == nameof(RecorderModel.IsRecording)) PromptForFreeCalls();
        switch (change.PropertyName)
        {
            case nameof(RecorderModel.IsRecording) when recorder.IsRecording:
                banner.Show(new Banner(Glyph.Record, "Record", L.T("Recording started"), recorder.RecordingName ?? "", L.T("Stop"), () =>
                {
                    if (recorder.IsRecording) recorder.Toggle();
                })
                {
                    SecondButton = recorder.NeverRecordLabel,
                    SecondAction = () => recorder.NeverRecordCurrentCall(discarding: true),
                }, recorder.NeverRecordLabel is null ? 6 : 10);
                break;
            case nameof(RecorderModel.UnknownCall) when recorder.UnknownCall is { } call:
                AskAbout(call);
                break;
            case nameof(RecorderModel.LastSaved) when recorder.LastSaved is { } file:
                var offersFreeCalls = services.Library.TrialStatus is { IsOffer: true };
                banner.Show(new Banner(Glyph.Saved, "Good", L.T("Recording saved"), Path.GetFileName(file),
                    offersFreeCalls ? L.T("Transcribe Free") : L.T("View"), () => View(file, offersFreeCalls)), 8);
                PromptForFreeCalls(file);
                break;
            case nameof(RecorderModel.LastDiscarded) when recorder.LastDiscarded is { } discarded:
                banner.Show(new Banner(Glyph.HangUp, "Secondary", L.T("{0} not answered", discarded), L.T("Nobody spoke, so nothing was kept.")), 6);
                break;
        }
    }

    private void AskAbout(DetectedCall call) =>
        banner.Show(new Banner(Glyph.Microphone, "Record", L.T("{0} is using the microphone", call.Label),
            L.T("Record it now and every time? You can change this in Settings."), L.T("Record"), () => services!.Recorder.AlwaysRecord(call))
        {
            DetailLines = 3,
            SecondButton = L.T("Never record {0}", call.Label),
        }, 30);

    private void View(string file, bool offersFreeCalls)
    {
        var library = services!.Library;
        var recordings = library.Recordings;
        var name = Path.GetFileName(file);
        if ((recordings.FirstOrDefault(recording => recording.FileName == name) ?? recordings.FirstOrDefault())?.Id is not { } id)
        {
            OpenMainWindow();
            return;
        }
        OpenCall(id);
        if (offersFreeCalls && library.TrialStatus is { IsOffer: true }) library.TrialPrompt = new TrialPrompt(id);
    }

    private void Announce(IReadOnlyList<BroadcastMessage> announced)
    {
        if (announced.Count == 0) return;
        var message = announced[0];
        var summary = message.Summary.Length == 0 ? L.T("A message from Digisensus") : message.Summary;
        if (tray is { } notifier && SystemNotifications.AreOn)
        {
            notifier.Notify(message.Title, summary, () => OpenMessages(message.Id));
            return;
        }
        banner.Show(new Banner(Glyph.Megaphone, "Accent", message.Title, summary, L.T("Open"), () => OpenMessages(message.Id)), 12);
    }

    private void PowerChanged(object sender, PowerModeChangedEventArgs change)
    {
        if (change.Mode == PowerModes.Resume) _ = CatchUpAfterWake();
    }

    private async Task CatchUpAfterWake()
    {
        try
        {
            await Task.Delay(SettleAfterWake, running.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        _ = Dispatcher.BeginInvoke(() =>
        {
            if (services is not { } woken) return;
            _ = woken.Library.ResumeTranscriptions();
            _ = woken.Messages.PollAsync(running.Token);
        });
    }

    private void AnnounceUpdate()
    {
        var version = services!.App.Version;
        var previous = Settings.GetString("lastRunVersion");
        Settings.Set("lastRunVersion", version);
        if (previous is null || previous == version) return;
        banner.Show(new Banner(Glyph.Updated, "Accent", L.T("Updated to {0}", version), L.T("Digisensus Recorder is up to date.")), 6);
    }

    private void Report(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        services?.Log.Write($"unhandled: {e.Exception}");
        MessageBox.Show(e.Exception.Message, AppPaths.AppName, MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }
}
