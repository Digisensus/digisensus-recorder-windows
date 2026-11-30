using System.Globalization;
using System.Runtime.InteropServices;
using DigisensusRecorder.Audio;
using DigisensusRecorder.Capture;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public abstract record AudioTest
{
    private AudioTest()
    {
    }

    public sealed record Idle : AudioTest;

    public sealed record Running : AudioTest;

    public sealed record Done(bool Me, bool Them) : AudioTest;

    public sealed record Failed(string Message) : AudioTest;
}

public sealed partial class RecorderModel
{
    public const string WholeSystemKey = "recordsWholeSystem";

    private const float HeardMe = 0.02f;
    private const float HeardThem = 0.005f;
    private static readonly TimeSpan TestLeadIn = TimeSpan.FromSeconds(0.5);
    private static readonly TimeSpan ChimeWait = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan TestRemainder = TimeSpan.FromSeconds(2.5);

    private sealed record TestHeard(AudioTest Result, bool? WholeSystem);

    private readonly Lock testGate = new();
    private float testPeakMe;
    private float testPeakThem;
    private AudioTest audioTest = new AudioTest.Idle();

    public AudioTest AudioTest
    {
        get => audioTest;
        private set
        {
            if (Set(ref audioTest, value)) Changed(nameof(IsTesting));
        }
    }

    public bool IsTesting => AudioTest is AudioTest.Running;

    public bool RecordsWholeSystem
    {
        get => settings.GetBool(WholeSystemKey);
        private set
        {
            if (value == RecordsWholeSystem) return;
            settings.Set(WholeSystemKey, value);
            Changed();
        }
    }

    public async Task RunAudioTestAsync()
    {
        if (IsRecording || IsBusy) return;
        IsBusy = true;
        var reported = engine.OnLevels;
        try
        {
            AudioTest = new AudioTest.Running();
            if (!MicrophoneAccess.IsAllowed)
            {
                AudioTest = new AudioTest.Failed(L.T("No sound, allow Microphone"));
                return;
            }
            MicHistory.Clear();
            AppHistory.Clear();
            lock (testGate) (testPeakMe, testPeakThem) = (0, 0);
            engine.OnLevels = (app, mic) =>
            {
                lock (testGate) (testPeakMe, testPeakThem) = (MathF.Max(testPeakMe, mic), MathF.Max(testPeakThem, app));
                reported?.Invoke(app, mic);
            };
            var microphone = MicID.Length == 0 ? null : MicID;
            var path = Path.Combine(Path.GetTempPath(), $"digisensus-test-{Guid.NewGuid():N}{RecordingFile.CaptureSuffix}");
            var heard = await Task.Run(() => HearOwnSoundAsync(microphone, path));
            AppLevel = 0;
            MicLevel = 0;
            if (heard.WholeSystem is { } wholeSystem) RecordsWholeSystem = wholeSystem;
            AudioTest = heard.Result;
        }
        finally
        {
            engine.OnLevels = reported;
            if (AudioTest is AudioTest.Running) AudioTest = new AudioTest.Idle();
            IsBusy = false;
        }
    }

    private async Task<TestHeard> HearOwnSoundAsync(string? microphone, string path)
    {
        TonePlayer? started = null;
        try
        {
            started = new TonePlayer();
            started.Start();
        }
        catch (Exception error) when (AudioFailure.Is(error))
        {
            started?.Dispose();
            log.Write($"audio test: no output ({Core.Log.Describe(error)})");
            return new TestHeard(new AudioTest.Failed(L.T("The speakers couldn't be started.")), null);
        }
        var chime = started;
        try
        {
            var heardThem = await HearsChimeAsync(chime, microphone, path, wholeSystem: false);
            var wholeSystem = engine.RecordsWholeSystem;
            if (heardThem || wholeSystem)
            {
                await Task.Delay(TestRemainder);
            }
            else
            {
                engine.Stop();
                TryDelete(path);
                log.Write("audio test: per-app capture heard nothing, trying the whole system");
                heardThem = await HearsChimeAsync(chime, microphone, path, wholeSystem: true);
                wholeSystem = true;
                await Task.Delay(TestRemainder - ChimeWait);
            }
            engine.Stop();
            var (me, them) = TestPeaks();
            log.Write(string.Create(CultureInfo.InvariantCulture,
                $"audio test: mic peak {me:F3}, app peak {them:F3}{(wholeSystem ? ", whole system" : "")}"));
            return new TestHeard(new AudioTest.Done(me > HeardMe, heardThem), heardThem ? wholeSystem : null);
        }
        catch (Exception error) when (IsCaptureFailure(error))
        {
            log.Write($"audio test failed: {Core.Log.Describe(error)}");
            var explained = error is UnauthorizedAccessException ? L.T("No sound, allow Microphone") : error.Message;
            return new TestHeard(new AudioTest.Failed(explained), null);
        }
        finally
        {
            engine.Stop();
            chime.Dispose();
            TryDelete(path);
        }
    }

    private async Task<bool> HearsChimeAsync(TonePlayer chime, string? microphone, string path, bool wholeSystem)
    {
        lock (testGate) testPeakThem = 0;
        engine.StartTest(microphone, path, wholeSystem);
        await Task.Delay(TestLeadIn);
        chime.Play(Tones.Chime());
        await Task.Delay(ChimeWait);
        return TestPeaks().Them > HeardThem;
    }

    private (float Me, float Them) TestPeaks()
    {
        lock (testGate) return (testPeakMe, testPeakThem);
    }
}
