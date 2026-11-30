using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public sealed class WindowsUpdateController : Observable, IUpdateController
{
    private const string AutomaticKey = "SUAutomaticallyUpdate";
    private const string BetasKey = "updateBetas";
    private const string LastCheckKey = "updateLastCheck";
    private const string StoreUpdates = "ms-windows-store://downloadsandupdates";

    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(24);
    private static readonly TimeSpan QuietPeriod = TimeSpan.FromSeconds(
        double.TryParse(Environment.GetEnvironmentVariable("DSREC_UPDATE_QUIET"), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
            ? seconds : 10 * 60);

    private readonly AppUpdates updates;
    private readonly RecorderModel recorder;
    private readonly LibraryStore library;
    private readonly ISettingsStore settings;
    private readonly IAppLog log;
    private readonly ILinkOpener links;
    private readonly DispatcherTimer timer;
    private bool installsAutomatically;
    private bool includesBetas;
    private PendingUpdate? pending;
    private DateTimeOffset? lastCheck;
    private bool isChecking;
    private bool isOutdated;
    private string? installer;
    private DateTimeOffset lastBusy = DateTimeOffset.Now;

    public WindowsUpdateController(WindowsAppInfo app, AppVersion version, AppUpdates updates, RecorderModel recorder, LibraryStore library,
        ISettingsStore settings, IAppLog log, ILinkOpener links, Dispatcher dispatcher)
    {
        this.updates = updates;
        this.recorder = recorder;
        this.library = library;
        this.settings = settings;
        this.log = log;
        this.links = links;
        ComesFromStore = app.Distribution == WindowsAppInfo.WindowsStore;
        IsEnabled = app.Distribution == WindowsAppInfo.WindowsDirect && updates.CanVerify && WindowsAppInfo.IsInstalled;
        installsAutomatically = settings.GetOptionalBool(AutomaticKey) ?? true;
        includesBetas = settings.GetBool(BetasKey);
        lastCheck = settings.GetString(LastCheckKey) is { } text ? DateText.ParseInternet(text) : null;
        timer = new DispatcherTimer(TimeSpan.FromSeconds(30), DispatcherPriority.Background, (_, _) => Tick(), dispatcher) { IsEnabled = false };
        recorder.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(RecorderModel.IsRecording)) Changed(nameof(RestartWaitsForRecording));
        };
        version.UpdateRequired += () => dispatcher.BeginInvoke(UpdateRequired);
        if (!IsEnabled) return;
        RemoveOldInstallers();
        timer.Start();
        dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => _ = CheckAsync(download: InstallsAutomatically));
    }

    public bool IsEnabled { get; }

    public bool ComesFromStore { get; }

    public bool IsOutdated
    {
        get => isOutdated;
        private set => Set(ref isOutdated, value);
    }

    public bool InstallsAutomatically
    {
        get => installsAutomatically;
        set
        {
            if (!Set(ref installsAutomatically, value)) return;
            settings.Set(AutomaticKey, value);
            if (value && IsEnabled && pending is { IsReady: false }) _ = CheckAsync(download: true);
        }
    }

    public bool IncludesBetas
    {
        get => includesBetas;
        set
        {
            if (!Set(ref includesBetas, value)) return;
            settings.Set(BetasKey, value);
            if (IsEnabled) _ = CheckAsync(download: InstallsAutomatically);
        }
    }

    public PendingUpdate? Pending
    {
        get => pending;
        private set
        {
            if (Set(ref pending, value)) Changed(nameof(RestartWaitsForRecording));
        }
    }

    public DateTimeOffset? LastCheck
    {
        get => lastCheck;
        private set => Set(ref lastCheck, value);
    }

    public bool CanCheck => IsEnabled && !isChecking;

    public Func<bool>? AppInUse { get; set; }

    public bool RestartWaitsForRecording => recorder.IsRecording && Pending?.IsReady == true;

    public static string UpdatesFolder => Path.Combine(AppPaths.Data, "Updates");

    public void CheckNow()
    {
        if (ComesFromStore) OpenStore();
        else if (IsEnabled) _ = CheckAsync(download: true);
    }

    public void OpenStore() => links.Open(StoreUpdates);

    private void UpdateRequired()
    {
        IsOutdated = true;
        if (IsEnabled) _ = CheckAsync(download: InstallsAutomatically);
    }

    public void InstallNow()
    {
        if (RestartWaitsForRecording) return;
        if (installer is { } ready) Install(ready);
        else CheckNow();
    }

    private bool IsQuiet
    {
        get
        {
            var busy = recorder.IsRecording || recorder.IsBusy || library.Transcribing.Count > 0 || library.Summarizing.Count > 0
                || AppInUse?.Invoke() == true;
            var now = DateTimeOffset.Now;
            if (busy) lastBusy = now;
            var lastActivity = recorder.LastCallSeen is { } seen && seen > lastBusy ? seen : lastBusy;
            return !busy && now - lastActivity > QuietPeriod;
        }
    }

    private void Tick()
    {
        var quiet = IsQuiet;
        if (installer is { } ready)
        {
            if (!InstallsAutomatically || !quiet) return;
            log.Write($"update: installing {Pending?.Version ?? "?"} now that the app is quiet");
            Install(ready);
        }
        else if (!isChecking && DateTimeOffset.Now - (LastCheck ?? DateTimeOffset.MinValue) > CheckInterval)
        {
            _ = CheckAsync(download: InstallsAutomatically);
        }
    }

    private async Task CheckAsync(bool download)
    {
        if (isChecking) return;
        isChecking = true;
        Changed(nameof(CanCheck));
        try
        {
            var release = await updates.LatestAsync(IncludesBetas, WindowsAppInfo.Architecture);
            LastCheck = DateTimeOffset.Now;
            settings.Set(LastCheckKey, DateText.InternetUTC(LastCheck.Value));
            if (release is not null && updates.IsNewer(release) && !updates.Runs(release))
            {
                log.Write($"update: {release.Version} needs Windows {release.MinimumSystem}, not offered");
                release = null;
            }
            if (release is null || !updates.IsNewer(release))
            {
                if (installer is null) Pending = null;
                return;
            }
            if (installer is null) Pending = new PendingUpdate(release.Version, IsReady: false);
            if (!download) return;
            installer = await updates.DownloadAsync(release, UpdatesFolder);
            Pending = new PendingUpdate(release.Version, IsReady: true);
            log.Write($"update: {release.Version} downloaded, waiting for a quiet moment");
        }
        catch (Exception error) when (error is HttpRequestException or UpdateRefused or IOException or UnauthorizedAccessException
            or OperationCanceledException)
        {
            log.Write($"update: {Core.Log.Describe(error)}");
        }
        finally
        {
            isChecking = false;
            Changed(nameof(CanCheck));
        }
    }

    private void Install(string path)
    {
        installer = null;
        var app = (RecorderApplication)Application.Current;
        try
        {
            app.RememberWindowForUpdate();
            Process.Start(new ProcessStartInfo(path, "/S") { UseShellExecute = true });
            log.Write($"update: started {Path.GetFileName(path)}");
            app.QuitForUpdate();
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or FileNotFoundException or InvalidOperationException)
        {
            log.Write($"update: could not start the installer: {error.Message}");
            Pending = Pending is { } waiting ? waiting with { IsReady = false } : null;
        }
    }

    private void RemoveOldInstallers()
    {
        try
        {
            if (!Directory.Exists(UpdatesFolder)) return;
            foreach (var file in Directory.EnumerateFiles(UpdatesFolder)) File.Delete(file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }
}
