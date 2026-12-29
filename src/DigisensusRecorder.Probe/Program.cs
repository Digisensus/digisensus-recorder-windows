using System.Diagnostics;
using DigisensusRecorder.Audio;
using DigisensusRecorder.Capture;
using DigisensusRecorder.Core;

return args.FirstOrDefault() switch
{
    "microphones" => ListMicrophones(),
    "sessions" => ListSessions(),
    "detect" => WatchForCalls(args.Skip(1).ToArray()),
    "record" => Record(args.Skip(1).ToArray()),
    "selftest" => SelfTest(),
    "titles" when args.Length > 1 => ListTitles(args[1]),
    _ => Usage(),
};

static int Usage()
{
    Console.WriteLine("""
        recorder-probe selftest
            Plays a short tone and checks that this program's own sound and the microphone are both recorded.
        recorder-probe microphones
            Lists the microphones Windows offers.
        recorder-probe sessions
            Lists the apps that have the microphone open right now.
        recorder-probe titles <name.exe>
            Lists a program's window titles, front to back, without and with its pop-ups.
        recorder-probe detect [seconds]
            Watches for a call starting and ending (default 60 seconds).
        recorder-probe record <file.ogg> (--app <name.exe> | --pid <id> | --system) [--seconds <n>] [--process] [--whole-system]
            Records one app (or everything) on the left channel and the microphone on the right.
            --process turns on levelling and crosstalk removal.
            --whole-system records everything the default output device plays, as on a Windows too old for per-app capture.
        """);
    return 2;
}

static int ListMicrophones()
{
    foreach (var microphone in Microphones.All())
    {
        Console.WriteLine($"{(microphone.IsDefault ? "*" : " ")} {microphone.Name}    {microphone.Id}");
    }
    return 0;
}

static int ListTitles(string executable)
{
    foreach (var title in CallDetector.PageTitles(executable, withPopUps: false)) Console.WriteLine($"window: {title}");
    foreach (var title in CallDetector.PageTitles(executable, withPopUps: true)) Console.WriteLine($"any: {title}");
    return 0;
}

static int ListSessions()
{
    var processes = ProcessTable.Snapshot();
    foreach (var session in MicrophoneUse.Sessions())
    {
        var name = processes.Name(session.ProcessId) ?? "?";
        var ancestry = string.Join(" < ", processes.SelfAndAncestors(session.ProcessId).Select(id => processes.Name(id)));
        Console.WriteLine($"{(session.IsActive ? "active  " : "inactive")} pid {session.ProcessId,-6} {name,-28} on {session.Device}"
            + $"{(session.IsSystemSounds ? " (system sounds)" : "")}    [{ancestry}]");
    }
    var call = CallDetector.CurrentCalls().FirstOrDefault();
    Console.WriteLine(call is null ? "No call detected." : $"Call detected: {call.Label} ({call.Identity.Usual?.ToString() ?? "Ask"}) {call.Source}");
    return 0;
}

static int WatchForCalls(string[] options)
{
    var seconds = options.Length > 0 && int.TryParse(options[0], out var parsed) ? parsed : 60;
    var clock = Stopwatch.StartNew();
    DetectedCall? last = null;
    Console.WriteLine($"Watching for {seconds} seconds. Start and end a call now.");
    while (clock.Elapsed.TotalSeconds < seconds)
    {
        var call = CallDetector.CurrentCalls().FirstOrDefault();
        if (call != last)
        {
            Console.WriteLine($"{clock.Elapsed.TotalSeconds,6:F1}s  {(call is null ? "no call" : $"{call.Label} ({call.Identity.Usual?.ToString() ?? "Ask"})  {call.Source}")}");
            last = call;
        }
        Thread.Sleep(1000);
    }
    return 0;
}

static int Record(string[] options)
{
    string? output = null;
    AudioSource? source = null;
    var seconds = 15;
    var process = false;
    var wholeSystem = false;
    for (var index = 0; index < options.Length; index++)
    {
        switch (options[index])
        {
            case "--app" when index + 1 < options.Length:
                var name = options[++index];
                if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name += ".exe";
                var roots = ProcessTable.Snapshot().RootsWithName(name).ToList();
                if (roots.Count == 0)
                {
                    Console.Error.WriteLine($"{name} is not running.");
                    return 1;
                }
                var chosen = roots[0];
                if (CallDetector.CurrentCalls().FirstOrDefault()?.Source is AudioSource.Application inCall && roots.Contains(inCall.ProcessId))
                {
                    chosen = inCall.ProcessId;
                }
                if (roots.Count > 1) Console.WriteLine($"{roots.Count} copies of {name} are running; recording pid {chosen}.");
                source = new AudioSource.Application(chosen, name);
                break;
            case "--pid" when index + 1 < options.Length && uint.TryParse(options[index + 1], out var processId):
                index++;
                source = new AudioSource.Application(processId, ProcessTable.Snapshot().Name(processId) ?? $"pid {processId}");
                break;
            case "--system":
                source = new AudioSource.SystemAudio();
                break;
            case "--seconds" when index + 1 < options.Length && int.TryParse(options[index + 1], out var wanted):
                index++;
                seconds = wanted;
                break;
            case "--process":
                process = true;
                break;
            case "--whole-system":
                wholeSystem = true;
                break;
            default:
                output ??= options[index];
                break;
        }
    }
    if (output is null || source is null) return Usage();

    output = Path.GetFullPath(output);
    var capture = RecordingFile.CapturePath(output);
    using var engine = new CaptureEngine();
    float appPeak = 0;
    float micPeak = 0;
    var levelLock = new object();
    engine.OnLevels = (app, mic) =>
    {
        lock (levelLock)
        {
            appPeak = MathF.Max(appPeak, app);
            micPeak = MathF.Max(micPeak, mic);
        }
    };
    Exception? failure = null;
    engine.OnFailure = error => failure = error;

    Console.WriteLine($"Recording {source} and the microphone for {seconds} seconds...");
    try
    {
        engine.Start(source, null, capture, autoBalance: process, removeCrosstalk: process, wholeSystem);
        if (engine.RecordsWholeSystem) Console.WriteLine("Per-app capture is not in use: recording everything the output device plays.");
    }
    catch (Exception error)
    {
        Console.Error.WriteLine($"Could not start: {error.GetType().Name} 0x{error.HResult:X8} {error.Message}");
        return 1;
    }

    var clock = Stopwatch.StartNew();
    while (clock.Elapsed.TotalSeconds < seconds && failure is null)
    {
        Thread.Sleep(1000);
        lock (levelLock)
        {
            Console.WriteLine($"{clock.Elapsed.TotalSeconds,5:F0}s  app {Meter(appPeak)}  mic {Meter(micPeak)}");
            appPeak = 0;
            micPeak = 0;
        }
    }
    var statistics = engine.Statistics;
    var speech = engine.Stop();
    if (failure is not null) Console.Error.WriteLine($"Stopped early: {failure.GetType().Name} 0x{failure.HResult:X8} {failure.Message}");

    foreach (var side in statistics)
    {
        var span = side.FirstTime is { } first && side.LastTime is { } last ? (last - first).TotalSeconds : 0;
        var audio = side.Frames / (double)side.SampleRate;
        Console.WriteLine($"{side.Name}: {side.Format}");
        Console.WriteLine($"    {side.Packets} packets, {audio:F3} s of audio over {span:F3} s, peak {side.Peak:F3}");
        Console.WriteLine($"    silent packets {side.SilentPackets}, gaps flagged {side.Discontinuities}, "
            + $"packets without a device time {side.PacketsWithoutDeviceTime}, starts at {side.FirstTime?.TotalSeconds:F3} s");
        Console.WriteLine($"    longest gap {side.LongestGap.TotalMilliseconds:F0} ms, {side.LongestGapAt.TotalSeconds:F2} s in");
    }
    if (speech is not null) Console.WriteLine($"Speech: them {speech.Them:F1} s, me {speech.Me:F1} s");

    var encoding = Stopwatch.StartNew();
    if (!RecordingFile.TryEncodeOpus(capture, output, RecordingBitrate.Standard * 1000, null, out var problem))
    {
        Console.Error.WriteLine($"Could not encode: {problem}");
        return 1;
    }
    File.Delete(capture);
    Console.WriteLine($"Wrote {output}: {OggOpusDecoder.Duration(output):F3} s, {new FileInfo(output).Length / 1024} KB, "
        + $"encoded in {encoding.Elapsed.TotalSeconds:F2} s");
    return failure is null ? 0 : 1;
}

static int SelfTest()
{
    Console.WriteLine($"Windows {Environment.OSVersion.Version}, {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}");
    Console.WriteLine("Per-app capture:");
    var perApp = SelfTestOf(wholeSystem: false);
    Console.WriteLine("Whole-system capture:");
    var everything = SelfTestOf(wholeSystem: true);
    return perApp && everything ? 0 : 1;
}

static bool SelfTestOf(bool wholeSystem)
{
    var output = Path.Combine(Path.GetTempPath(), $"recorder-probe-selftest-{Guid.NewGuid():N}.ogg");
    var capture = RecordingFile.CapturePath(output);
    try
    {
        using var engine = new CaptureEngine();
        using var tones = new TonePlayer();
        engine.StartTest(null, capture, wholeSystem);
        if (engine.RecordsWholeSystem != wholeSystem) Console.WriteLine("    Windows refused per-app capture; whole-system capture took over.");
        tones.Start();
        tones.Play(Tones.Tone(1_000, 0.2, 0.5), looping: true);
        Thread.Sleep(3000);
        tones.Stop();
        Thread.Sleep(300);
        var statistics = engine.Statistics;
        engine.Stop();

        foreach (var side in statistics)
        {
            var span = side.FirstTime is { } first && side.LastTime is { } last ? (last - first).TotalSeconds : 0;
            Console.WriteLine($"    {side.Name}: {side.Format}; {side.Packets} packets, "
                + $"{side.Frames / (double)side.SampleRate:F3} s of audio over {span:F3} s, peak {side.Peak:F4}, "
                + $"without a device time {side.PacketsWithoutDeviceTime}, starts at {side.FirstTime?.TotalSeconds:F3} s");
        }
        if (!RecordingFile.TryEncodeOpus(capture, output, RecordingBitrate.Standard * 1000, null, out var problem))
        {
            Console.WriteLine($"    FAIL: could not encode ({problem})");
            return false;
        }

        long frames = 0;
        float appPeak = 0;
        float micPeak = 0;
        OggOpusDecoder.Decode(output, (samples, count) =>
        {
            frames += count;
            for (var frame = 0; frame < count; frame++)
            {
                appPeak = MathF.Max(appPeak, MathF.Abs(samples[frame * 2]));
                micPeak = MathF.Max(micPeak, MathF.Abs(samples[frame * 2 + 1]));
            }
        });
        Console.WriteLine($"    File: {frames / (double)StereoWriter.SampleRate:F3} s, app channel peak {appPeak:F4}, microphone channel peak {micPeak:F4}");

        var appHeard = appPeak > 0.02f;
        var microphoneRan = statistics.Any(side => side.Name.StartsWith("microphone", StringComparison.Ordinal) && side.Packets > 0);
        Console.WriteLine(appHeard ? "    PASS: this program's own sound was recorded." : "    FAIL: this program's own sound was not recorded.");
        Console.WriteLine(!microphoneRan ? "    FAIL: the microphone delivered nothing."
            : micPeak > 0 ? "    PASS: the microphone delivered audio."
            : "    PASS, with a warning: the microphone is running but completely silent (muted, or nothing is connected).");
        return appHeard && microphoneRan;
    }
    catch (Exception error)
    {
        Console.WriteLine($"    FAIL: {error.GetType().Name} 0x{error.HResult:X8} {error.Message}");
        Console.WriteLine(error.StackTrace);
        return false;
    }
    finally
    {
        File.Delete(capture);
        File.Delete(output);
    }
}

static string Meter(float peak)
{
    var decibels = peak > 0 ? 20 * MathF.Log10(peak) : -100;
    var filled = (int)Math.Clamp((decibels + 60) / 3, 0, 20);
    return $"[{new string('#', filled)}{new string(' ', 20 - filled)}] {decibels,6:F1} dB";
}
