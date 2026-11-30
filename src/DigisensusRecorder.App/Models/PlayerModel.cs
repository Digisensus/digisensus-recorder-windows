using System.Windows.Threading;
using DigisensusRecorder.Audio;
using DigisensusRecorder.Capture;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public sealed class PlayerModel : Observable, IDisposable
{
    public const int WaveformBins = 600;
    public static readonly IReadOnlyList<float> Rates = [1f, 1.25f, 1.5f, 2f];

    private static readonly TimeSpan TimerInterval = TimeSpan.FromSeconds(0.05);
    private const int TicksBetweenFileChecks = 20;

    private readonly Dispatcher dispatcher;
    private readonly IAppLog log;
    private readonly DispatcherTimer timer;
    private PlaybackSource? player;
    private AudioOutput? output;
    private CancellationTokenSource? loadTask;
    private string? file;
    private int ticks;
    private bool isPreparing;
    private bool isPlaying;
    private double duration;
    private string? failure;
    private IReadOnlyList<float[]> peaks = Waveform.Empty;
    private double currentTime;
    private float rate = 1;
    private ChannelMode channelMode = ChannelMode.Both;

    public PlayerModel(Dispatcher dispatcher, IAppLog? log = null)
    {
        this.dispatcher = dispatcher;
        this.log = log ?? NoLog.Instance;
        timer = new DispatcherTimer(TimerInterval, DispatcherPriority.Normal, (_, _) => Tick(), dispatcher) { IsEnabled = false };
    }

    public bool IsPreparing
    {
        get => isPreparing;
        private set => Set(ref isPreparing, value);
    }

    public bool IsPlaying
    {
        get => isPlaying;
        private set => Set(ref isPlaying, value);
    }

    public double Duration
    {
        get => duration;
        private set => Set(ref duration, value);
    }

    public string? Failure
    {
        get => failure;
        private set => Set(ref failure, value);
    }

    public IReadOnlyList<float[]> Peaks
    {
        get => peaks;
        private set => Set(ref peaks, value);
    }

    public double CurrentTime
    {
        get => currentTime;
        private set => Set(ref currentTime, value);
    }

    public float Rate
    {
        get => rate;
        set
        {
            if (!Set(ref rate, value)) return;
            if (player is not null) player.Rate = value;
        }
    }

    public ChannelMode ChannelMode
    {
        get => channelMode;
        set
        {
            if (!Set(ref channelMode, value)) return;
            if (player is not null) player.ChannelMode = value;
        }
    }

    public void Load(string url)
    {
        Unload();
        if (!File.Exists(url))
        {
            Failure = L.T("The audio file is missing.");
            return;
        }
        IsPreparing = true;
        file = url;
        loadTask = new CancellationTokenSource();
        _ = LoadAsync(url, loadTask.Token);
    }

    public void Unload()
    {
        loadTask?.Cancel();
        loadTask = null;
        StopTimer();
        output?.Dispose();
        output = null;
        player?.Dispose();
        player = null;
        file = null;
        IsPlaying = false;
        IsPreparing = false;
        Failure = null;
        Duration = 0;
        CurrentTime = 0;
        Peaks = Waveform.Empty;
    }

    public void TogglePlayback()
    {
        if (player is null || output is null) return;
        if (IsPlaying)
        {
            output.Pause();
            StopTimer();
            IsPlaying = false;
            CurrentTime = HeardTime();
            return;
        }
        if (FileIsGone()) return;
        if (CurrentTime >= Duration - 0.05) MoveTo(0);
        output.Play();
        StartTimer();
        IsPlaying = true;
    }

    public void Seek(double time)
    {
        if (player is null) return;
        MoveTo(Math.Min(Math.Max(0, time), Math.Max(0, Duration - 0.01)));
    }

    public void CycleRate()
    {
        var index = 0;
        while (index < Rates.Count && Rates[index] != Rate) index++;
        Rate = Rates[(index + 1) % Rates.Count];
    }

    public void Dispose() => Unload();

    private async Task LoadAsync(string url, CancellationToken cancellation)
    {
        var playable = await Task.Run(() => Open(url));
        if (cancellation.IsCancellationRequested)
        {
            playable?.Dispose();
            return;
        }
        if (playable is null)
        {
            IsPreparing = false;
            Failure = L.T("This file can't be played.");
            return;
        }
        playable.Rate = Rate;
        playable.ChannelMode = ChannelMode;
        player = playable;
        var created = new AudioOutput(playable.Read, new WasapiOutputDevice());
        created.OnEnded = () => dispatcher.BeginInvoke(() => Finished(created));
        created.OnFailure = error => dispatcher.BeginInvoke(() => Interrupted(created, error));
        output = created;
        Duration = playable.Duration;
        IsPreparing = false;

        var measured = await Task.Run(() => Waveform.Peaks(url, WaveformBins, cancellation, partial => dispatcher.BeginInvoke(() =>
        {
            if (!cancellation.IsCancellationRequested) Peaks = partial;
        })));
        if (!cancellation.IsCancellationRequested) Peaks = measured;
    }

    private PlaybackSource? Open(string url)
    {
        try
        {
            return new PlaybackSource(url);
        }
        catch (Exception error) when (error is OggOpusException or IOException or UnauthorizedAccessException)
        {
            log.Write($"could not open {Path.GetFileName(url)} for playback: {Log.Describe(error)}");
            return null;
        }
    }

    private void MoveTo(double time)
    {
        var playing = player;
        if (playing is null || output is null) return;
        output.Flush(() => playing.Seek(time));
        CurrentTime = time;
    }

    private double HeardTime()
    {
        if (player is null || output is null) return CurrentTime;
        return Math.Min(Duration, player.PositionHeard(output.QueuedFrames));
    }

    private void Tick()
    {
        if (player is null) return;
        ticks++;
        if (ticks % TicksBetweenFileChecks == 0 && FileIsGone()) return;
        CurrentTime = HeardTime();
    }

    private bool FileIsGone()
    {
        if (file is null || File.Exists(file)) return false;
        Unload();
        Failure = L.T("The audio file is missing.");
        return true;
    }

    private void Finished(AudioOutput finished)
    {
        if (finished != output) return;
        StopTimer();
        IsPlaying = false;
        CurrentTime = Duration;
    }

    private void Interrupted(AudioOutput interrupted, Exception error)
    {
        if (interrupted != output) return;
        log.Write($"playback stopped: {Log.Describe(error)}");
        StopTimer();
        IsPlaying = false;
        CurrentTime = HeardTime();
    }

    private void StartTimer()
    {
        ticks = 0;
        timer.Start();
    }

    private void StopTimer() => timer.Stop();
}
