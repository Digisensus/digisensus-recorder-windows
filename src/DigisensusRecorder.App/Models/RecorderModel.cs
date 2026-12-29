using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows.Input;
using System.Windows.Threading;
using DigisensusRecorder.Audio;
using DigisensusRecorder.Capture;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public sealed record AppChoice(string Name, string Source);

public sealed record MicChoice(string Name, string? DeviceID)
{
    public string Id => DeviceID ?? "";
}

public sealed partial class RecorderModel : Observable, IDisposable
{
    public const string SystemSource = "system";
    private const string NoSelection = "\u0000";
    public const int HistoryLength = 110;

    private static readonly TimeSpan CallEndGrace = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan CallEndPadding = TimeSpan.FromSeconds(1);
    private const double MinimumSpeechMe = 1.0;
    private const double MinimumSpeechThem = 2.0;

    private sealed record PendingEncode(string Capture, string Final, double? Keep = null);

    private readonly CaptureEngine engine = new();
    private readonly ISettingsStore settings;
    private readonly IAppLog log;
    private readonly Dispatcher dispatcher;
    private readonly DispatcherTimer timer;
    private readonly CancellationTokenSource watching = new();
    private readonly CallWatch watch;

    private string source = SystemSource;
    private string micID = "";
    private bool autoBalance = true;
    private bool removeCrosstalk = true;
    private volatile bool autoRecord;
    private string? autoStatus;
    private bool isRecording;
    private bool isBusy;
    private TimeSpan elapsed;
    private float appLevel;
    private float micLevel;
    private string liveNotes = "";
    private DetectedCall? currentCall;
    private DetectedCall? unknownCall;
    private bool autoStarted;
    private string? lastFile;
    private string? lastSaved;
    private string? lastDiscarded;
    private string? message;

    private DateTimeOffset? startedAt;
    private DateTimeOffset? lastCallSeen;
    private bool autoSuppressed;
    private PendingEncode? pendingEncode;
    private string? detectionFailure;

    public RecorderModel(LibraryStore library, bool libraryIsTemporary, ISettingsStore settings, IAppLog log, Dispatcher dispatcher)
    {
        Library = library;
        Folder = library.Folder;
        this.settings = settings;
        this.log = log;
        this.dispatcher = dispatcher;
        Rules = new CallRules(settings);
        watch = new CallWatch(Rules);
        NeverRecord = new Command(() => NeverRecordCurrentCall(discarding: false));

        source = settings.GetString("source") ?? SystemSource;
        micID = settings.GetString("mic") ?? "";
        autoBalance = settings.GetOptionalBool("autoBalance") ?? true;
        removeCrosstalk = settings.GetOptionalBool("removeCrosstalk") ?? true;
        autoRecord = settings.GetBool("autoRecord");

        engine.OnLevels = (app, mic) => dispatcher.BeginInvoke(() => Levels(app, mic));
        engine.OnFailure = error => dispatcher.BeginInvoke(() => RecordingFailed(error));
        timer = new DispatcherTimer(TimeSpan.FromSeconds(0.5), DispatcherPriority.Normal, (_, _) => Tick(), dispatcher) { IsEnabled = false };

        if (libraryIsTemporary)
        {
            message = L.T("The library couldn't be opened, so titles, transcripts and summaries made now won't be kept. Recordings are still saved. Quit and reopen Digisensus Recorder to try again.");
        }
        _ = RefreshDevicesAsync();
        RecoverCaptures();
        _ = Task.Run(() => WatchCallsAsync(watching.Token));
    }

    public LibraryStore Library { get; }

    public CallRules Rules { get; }

    public ICommand NeverRecord { get; }

    public string Folder { get; }

    public ObservableCollection<AppChoice> Apps { get; } = [];

    public ObservableCollection<MicChoice> Mics { get; } = [];

    public ObservableCollection<float> AppHistory { get; } = [];

    public ObservableCollection<float> MicHistory { get; } = [];

    public string Source
    {
        get => source;
        set
        {
            if (value is null || value == NoSelection || SameSource(value, source)) return;
            if (!Apps.Any(choice => SameSource(choice.Source, value))) Apps.Insert(0, new AppChoice(Path.GetFileNameWithoutExtension(value), value));
            source = Apps.First(choice => SameSource(choice.Source, value)).Source;
            Changed();
            SaveSelections();
            Changed(nameof(SourceName));
        }
    }

    public string MicID
    {
        get => micID;
        set
        {
            if (value is null || value == NoSelection || !Set(ref micID, value)) return;
            SaveSelections();
            Changed(nameof(MicName));
        }
    }

    public bool AutoBalance
    {
        get => autoBalance;
        set
        {
            if (Set(ref autoBalance, value)) SaveSelections();
        }
    }

    public bool RemoveCrosstalk
    {
        get => removeCrosstalk;
        set
        {
            if (Set(ref removeCrosstalk, value)) SaveSelections();
        }
    }

    public bool CleanUpAudio
    {
        get => AutoBalance && RemoveCrosstalk;
        set
        {
            AutoBalance = value;
            RemoveCrosstalk = value;
            Changed();
        }
    }

    public int Bitrate
    {
        get => RecordingBitrate.Chosen(settings);
        set
        {
            if (value == Bitrate) return;
            RecordingBitrate.Choose(value, settings);
            Changed();
        }
    }

    public bool AutoRecord
    {
        get => autoRecord;
        set
        {
            if (autoRecord == value) return;
            autoRecord = value;
            settings.Set("autoRecord", value);
            Changed();
            if (!value) AutoStatus = null;
        }
    }

    public string? AutoStatus
    {
        get => autoStatus;
        private set => Set(ref autoStatus, value);
    }

    public bool IsRecording
    {
        get => isRecording;
        private set
        {
            if (Set(ref isRecording, value)) ChangedAll(nameof(RecordLabel), nameof(RecordingName), nameof(NeverRecordLabel));
        }
    }

    public bool IsBusy
    {
        get => isBusy;
        private set => Set(ref isBusy, value);
    }

    public TimeSpan Elapsed
    {
        get => elapsed;
        private set
        {
            if (Set(ref elapsed, value)) ChangedAll(nameof(ElapsedText), nameof(RecordLabel));
        }
    }

    public string ElapsedText => Clock(Elapsed);

    public string RecordLabel => IsRecording ? $"{L.T("Stop")}  {ElapsedText}" : L.T("Record");

    public float AppLevel
    {
        get => appLevel;
        private set => Set(ref appLevel, value);
    }

    public float MicLevel
    {
        get => micLevel;
        private set => Set(ref micLevel, value);
    }

    public string LiveNotes
    {
        get => liveNotes;
        set => Set(ref liveNotes, value ?? "");
    }

    public DetectedCall? CurrentCall
    {
        get => currentCall;
        private set
        {
            if (Set(ref currentCall, value)) Changed(nameof(NeverRecordLabel));
        }
    }

    public DetectedCall? UnknownCall
    {
        get => unknownCall;
        private set => Set(ref unknownCall, value);
    }

    public string? NeverRecordLabel => IsRecording && AutoStarted && CurrentCall is { } call
        ? L.T("Never record {0}", Recording.SourceTitle(call.Label)) : null;

    public bool AutoStarted
    {
        get => autoStarted;
        private set
        {
            if (Set(ref autoStarted, value)) Changed(nameof(NeverRecordLabel));
        }
    }

    public string? LastFile
    {
        get => lastFile;
        private set
        {
            if (Set(ref lastFile, value)) Changed(nameof(RecordingName));
        }
    }

    public string? LastSaved
    {
        get => lastSaved;
        private set => Set(ref lastSaved, value);
    }

    public string? LastDiscarded
    {
        get => lastDiscarded;
        private set => Set(ref lastDiscarded, value);
    }

    public string? Message
    {
        get => message;
        set => Set(ref message, value);
    }

    public DateTimeOffset? LastCallSeen => lastCallSeen;

    public string? RecordingName => Path.GetFileName(pendingEncode?.Final ?? LastFile);

    public string MicName => Mics.FirstOrDefault(mic => mic.Id == MicID)?.Name ?? L.T("System default");

    public string SourceName => Apps.FirstOrDefault(app => app.Source == Source)?.Name ?? L.T("All apps");

    public static string Clock(TimeSpan interval)
    {
        var seconds = (long)interval.TotalSeconds;
        return seconds >= 3600
            ? string.Create(CultureInfo.InvariantCulture, $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{seconds / 60}:{seconds % 60:00}");
    }

    public async Task RefreshDevicesAsync()
    {
        var wanted = Source;
        var (apps, mics, wantedIsRunning) = await Task.Run(() => (RunningApps(), ConnectedMicrophones(), IsRunning(wanted)));
        var choices = apps.ToList();
        if (wanted != SystemSource && !choices.Any(choice => SameSource(choice.Source, wanted)))
        {
            var name = Path.GetFileNameWithoutExtension(wanted);
            choices.Insert(0, new AppChoice(wantedIsRunning ? name : L.T("{0} (not running)", name), wanted));
        }
        choices.Add(new AppChoice(L.T("All apps"), SystemSource));
        var chosenSource = Source;
        var chosenMic = mics.Any(mic => mic.Id == MicID) ? MicID : "";
        Replace(Apps, choices);
        Replace(Mics, mics);
        var shownSource = choices.FirstOrDefault(choice => SameSource(choice.Source, chosenSource))?.Source ?? SystemSource;
        source = NoSelection;
        micID = NoSelection;
        ChangedAll(nameof(Source), nameof(MicID));
        source = shownSource;
        micID = chosenMic;
        ChangedAll(nameof(Source), nameof(MicID), nameof(SourceName), nameof(MicName));
    }

    public void Toggle()
    {
        if (IsRecording && AutoStarted) autoSuppressed = true;
        _ = IsRecording ? StopAsync() : StartAsync();
    }

    public async Task StartAsync(DetectedCall? detected = null)
    {
        if (IsRecording || IsBusy) return;
        IsBusy = true;
        try
        {
            Message = null;
            if (detected?.Source is AudioSource.Application detectedApp) Source = detectedApp.ExecutableName;
            SaveSelections();
            if ((detected?.Source ?? await Task.Run(ChosenSource)) is not { } audioSource)
            {
                Message = L.T("{0} isn't running. Open it, or choose All apps, then record again.", SourceName);
                return;
            }

            Directory.CreateDirectory(Folder);
            var began = DateTimeOffset.Now;
            var stamp = began.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
            var final = UnusedRecordingPath(Folder, $"rec-{stamp}" + (detected is null ? "" : $"-{detected.Identity.FileLabel}"));
            var capture = RecordingFile.CapturePath(final);
            var microphone = MicID.Length == 0 ? null : MicID;
            var (balance, crosstalk, wholeSystem) = (AutoBalance, RemoveCrosstalk, RecordsWholeSystem);
            await Task.Run(() => engine.Start(audioSource, microphone, capture, balance, crosstalk, wholeSystem));

            pendingEncode = new PendingEncode(capture, final);
            log.Write($"recording started: {Path.GetFileName(capture)}, source {audioSource}"
                + (engine.RecordsWholeSystem ? ", whole system" : ""));
            LastFile = capture;
            LiveNotes = "";
            AppHistory.Clear();
            MicHistory.Clear();
            CurrentCall = detected;
            AutoStarted = detected is not null;
            IsRecording = true;
            if (detected is not null) AutoStatus = L.T("Auto-recording {0} call", detected.Label);
            startedAt = DateTimeOffset.Now;
            Elapsed = TimeSpan.Zero;
            timer.Start();
        }
        catch (Exception error) when (IsCaptureFailure(error))
        {
            log.Write($"start failed: {Core.Log.Describe(error)}");
            if (detected is not null) autoSuppressed = true;
            Message = error is NoMicrophoneException
                ? L.T("No microphone was found. Connect one, or allow microphone access for desktop apps in Windows Settings › Privacy & security › Microphone.")
                : error.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void AlwaysRecord(DetectedCall call) => Rules.Set(RecordingChoice.Record, call.Identity.Rule(RecordingChoice.Record));

    public void NeverRecordCurrentCall(bool discarding)
    {
        if (!IsRecording || !AutoStarted || CurrentCall is not { } call) return;
        Rules.Set(RecordingChoice.Never, call.Identity.Rule(RecordingChoice.Never));
        autoSuppressed = true;
        _ = StopAsync(discarding);
    }

    public Task StopAsync() => StopAsync(discarding: false);

    private async Task StopAsync(bool discarding)
    {
        if (!IsRecording || IsBusy) return;
        IsBusy = true;
        try
        {
            var speech = await Task.Run(engine.Stop);
            var began = startedAt ?? DateTimeOffset.Now;
            var duration = (DateTimeOffset.Now - began).TotalSeconds;
            if (speech is not null)
            {
                log.Write(string.Create(CultureInfo.InvariantCulture, $"speech heard: me {speech.Me:F1} s, them {speech.Them:F1} s"));
            }
            var unanswered = AutoStarted && speech is not null && speech.Me < MinimumSpeechMe && speech.Them < MinimumSpeechThem;
            if (AutoStarted && !autoSuppressed && lastCallSeen is { } seen && pendingEncode is not null)
            {
                var keep = (seen - began + CallEndPadding).TotalSeconds;
                if (keep > 1 && keep < duration)
                {
                    pendingEncode = pendingEncode with { Keep = keep };
                    duration = keep;
                }
            }
            timer.Stop();
            startedAt = null;
            IsRecording = false;
            AppLevel = 0;
            MicLevel = 0;
            AutoStarted = false;

            if (unanswered || discarding)
            {
                var label = CurrentCall?.Label ?? "Call";
                log.Write($"discarding {(discarding ? "unwanted" : "unanswered")} {label} call ({Path.GetFileName(LastFile) ?? "-"})");
                if (pendingEncode is { } discarded) TryDelete(discarded.Capture);
                if (LastFile is { } last) TryDelete(last);
                pendingEncode = null;
                LastFile = null;
                if (!discarding) LastDiscarded = Recording.ChannelNameFor(CurrentCall?.Label);
                return;
            }

            var notes = LiveNotes.Trim();
            LiveNotes = "";
            if (pendingEncode is not { } pending) return;
            pendingEncode = null;
            RecordingFile.KeepNotes(notes, pending.Final);
            var call = CurrentCall is { } detected
                ? new CallSource(detected.Label, (detected.Source as AudioSource.Application)?.ExecutableName)
                : null;
            var id = Library.RegisterProcessing(pending.Final, began, duration, call, notes.Length == 0 ? null : notes);
            Message = L.T("Compressing…");
            var encoded = await Task.Run(() => FinishEncode(pending) || FinishEncode(pending));
            if (encoded)
            {
                TryDelete(RecordingFile.NotesPath(pending.Final));
                if (id is { } saved) _ = Library.FinishProcessing(saved, pending.Final, duration);
                LastFile = pending.Final;
                LastSaved = pending.Final;
                Message = null;
            }
            else
            {
                if (id is { } abandoned) Library.AbandonProcessing(abandoned);
                LastFile = null;
                Message = L.T("Couldn't compress this recording. It's kept and will be saved when Digisensus Recorder next starts.");
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void StopBeforeQuit()
    {
        watching.Cancel();
        if (!IsRecording) return;
        var pending = pendingEncode;
        if (pending is not null) RecordingFile.KeepNotes(LiveNotes, pending.Final);
        var finished = Task.Run(() =>
        {
            engine.Stop();
            if (pending is not null) FinishEncode(pending);
        });
        finished.Wait(TimeSpan.FromSeconds(20));
    }

    public void RevealFolder()
    {
        Directory.CreateDirectory(Folder);
        new WindowsShell().OpenFile(Folder);
    }

    public void Dispose()
    {
        watching.Cancel();
        watching.Dispose();
        engine.Dispose();
    }

    private void Levels(float app, float mic)
    {
        AppLevel = app;
        MicLevel = mic;
        Push(AppHistory, app);
        Push(MicHistory, mic);
    }

    private static void Push(ObservableCollection<float> history, float level)
    {
        history.Add(level);
        while (history.Count > HistoryLength) history.RemoveAt(0);
    }

    private void Tick()
    {
        if (startedAt is { } began) Elapsed = DateTimeOffset.Now - began;
    }

    private void RecordingFailed(Exception error)
    {
        if (!IsRecording) return;
        Message = L.T("Recording stopped: {0}", error.Message);
        _ = StopAsync();
    }

    private async Task WatchCallsAsync(CancellationToken cancellation)
    {
        using var everySecond = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            while (await everySecond.WaitForNextTickAsync(cancellation))
            {
                if (!autoRecord) continue;
                IReadOnlyList<DetectedCall> calls = [];
                try
                {
                    calls = CallDetector.CurrentCalls();
                    detectionFailure = null;
                }
                catch (Exception error) when (error is not OperationCanceledException)
                {
                    NoteDetectionFailure(error);
                }
                try
                {
                    await dispatcher.InvokeAsync(() => PollCalls(calls));
                }
                catch (Exception error) when (error is not OperationCanceledException)
                {
                    NoteDetectionFailure(error);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void NoteDetectionFailure(Exception error)
    {
        var described = Core.Log.Describe(error);
        if (described == detectionFailure) return;
        detectionFailure = described;
        log.Write($"call detection failed: {described}");
    }

    private void PollCalls(IReadOnlyList<DetectedCall> calls)
    {
        if (!AutoRecord)
        {
            AutoStatus = null;
            return;
        }
        var now = DateTimeOffset.Now;
        var recorded = IsRecording && AutoStarted ? CurrentCall : null;
        var news = watch.Follow([.. calls.Select(call => call.Identity)], recorded?.Identity, !IsRecording && !IsBusy, now);
        if (news.Unknown is { } unknown) UnknownCall = calls.First(call => call.Identity == unknown);
        if (news.Ongoing is { } ongoing)
        {
            lastCallSeen = now;
            if (recorded is not null) CurrentCall = recorded with { Identity = ongoing };
            if (!IsRecording && !IsBusy && !autoSuppressed && news.IsSteady) _ = StartAsync(calls.First(call => call.Identity == ongoing));
            if (!IsRecording)
            {
                AutoStatus = autoSuppressed
                    ? L.T("{0} call – not recording", ongoing.Name) : L.T("{0} call detected…", ongoing.Name);
            }
        }
        else
        {
            var callEnded = now - (lastCallSeen ?? DateTimeOffset.MinValue) > CallEndGrace;
            if (callEnded) autoSuppressed = false;
            if (IsRecording && AutoStarted && !IsBusy && callEnded) _ = StopAsync();
            if (!IsRecording) AutoStatus = L.T("Waiting for a call…");
        }
    }

    private AudioSource? ChosenSource()
    {
        if (Source == SystemSource) return new AudioSource.SystemAudio();
        var name = Source;
        var roots = ProcessTable.Snapshot().RootsWithName(name).ToList();
        if (roots.Count == 0) return null;
        var chosen = roots[0];
        try
        {
            var inCall = CallDetector.CurrentCalls().Select(call => call.Source).OfType<AudioSource.Application>()
                .FirstOrDefault(application => roots.Contains(application.ProcessId));
            if (inCall is not null) chosen = inCall.ProcessId;
        }
        catch (Exception error) when (AudioFailure.Is(error))
        {
        }
        return new AudioSource.Application(chosen, name);
    }

    private void RecoverCaptures()
    {
        var folder = Folder;
        _ = Task.Run(async () =>
        {
            if (!Directory.Exists(folder)) return;
            var recovered = new List<string>();
            foreach (var capture in Directory.EnumerateFiles(folder).Where(RecordingFile.IsCapture))
            {
                var recording = RecordingFile.RecordingPath(capture);
                var saved = RecordingFile.TryEncodeOpus(capture, recording, Bitrate * 1000, null, out _);
                if (saved)
                {
                    TryDelete(capture);
                    recovered.Add(recording);
                }
                log.Write($"recovering {Path.GetFileName(capture)}: {(saved ? "ok" : "FAILED")}");
            }
            if (recovered.Count > 0) await Library.ReindexAsync(recovered);
        });
    }

    private bool FinishEncode(PendingEncode pending)
    {
        var encoded = RecordingFile.TryEncodeOpus(pending.Capture, pending.Final, Bitrate * 1000, pending.Keep, out var failure);
        log.Write($"opus encode {Path.GetFileName(pending.Final)}: {(encoded ? "ok" : $"FAILED ({failure})")}"
            + (pending.Keep is { } keep ? string.Create(CultureInfo.InvariantCulture, $", trimmed to {keep:F1} s") : ""));
        if (encoded) TryDelete(pending.Capture);
        return encoded;
    }

    private static string UnusedRecordingPath(string folder, string name)
    {
        string Candidate(int attempt) =>
            Path.Combine(folder, (attempt == 1 ? name : $"{name}-{attempt}") + $".{RecordingFile.FileExtension}");
        var attempt = 1;
        while (File.Exists(Candidate(attempt)) || File.Exists(RecordingFile.CapturePath(Candidate(attempt)))) attempt += 1;
        return Candidate(attempt);
    }

    private void SaveSelections()
    {
        settings.Set("source", Source);
        settings.Set("mic", MicID);
        settings.Set("autoBalance", AutoBalance);
        settings.Set("removeCrosstalk", RemoveCrosstalk);
    }

    private static IReadOnlyList<AppChoice> RunningApps()
    {
        var own = Environment.ProcessId;
        var choices = new Dictionary<string, AppChoice>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.Id == own || process.MainWindowHandle == 0 || process.MainWindowTitle.Length == 0) continue;
                    var executable = process.ProcessName + ".exe";
                    choices.TryAdd(executable, new AppChoice(Described(process) ?? process.ProcessName, executable));
                }
                catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
                {
                }
            }
        }
        return [.. choices.Values.OrderBy(choice => choice.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    private static bool IsRunning(string executable)
    {
        if (executable == SystemSource) return true;
        var processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(executable));
        foreach (var process in processes) process.Dispose();
        return processes.Length > 0;
    }

    private static string? Described(Process process)
    {
        try
        {
            return process.MainModule?.FileVersionInfo.FileDescription?.Trim() is { Length: > 0 } description ? description : null;
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return null;
        }
    }

    private static IReadOnlyList<MicChoice> ConnectedMicrophones()
    {
        var mics = new List<MicChoice> { new(L.T("System default"), null) };
        try
        {
            mics.AddRange(Microphones.All().Select(microphone => new MicChoice(microphone.Name, microphone.Id)));
        }
        catch (Exception error) when (AudioFailure.Is(error))
        {
        }
        return mics;
    }

    private static bool SameSource(string one, string other) => string.Equals(one, other, StringComparison.OrdinalIgnoreCase);

    private static void Replace<T>(ObservableCollection<T> collection, IEnumerable<T> items)
    {
        collection.Clear();
        foreach (var item in items) collection.Add(item);
    }

    private static bool IsCaptureFailure(Exception error) =>
        AudioFailure.Is(error) || error is IOException or InvalidOperationException;

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }
}
