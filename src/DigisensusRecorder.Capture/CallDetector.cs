using DigisensusRecorder.Core;

namespace DigisensusRecorder.Capture;

public abstract record AudioSource
{
    public sealed record Application(uint ProcessId, string ExecutableName) : AudioSource;

    public sealed record SystemAudio : AudioSource;
}

public sealed record DetectedCall(CallIdentity Identity, AudioSource Source)
{
    public string Label => Identity.Name;
}

public static class CallDetector
{
    private sealed record KnownApp(string ExecutableName, string Label, bool IsBrowser = false);

    private static readonly KnownApp[] KnownApps =
    [
        new("zoom.exe", "Zoom"),
        new("ms-teams.exe", "Teams"),
        new("teams.exe", "Teams"),
        new("slack.exe", "Slack"),
        new("whatsapp.exe", "WhatsApp"),
        new("whatsapp.root.exe", "WhatsApp"),
        new("discord.exe", "Discord"),
        new("webex.exe", "Webex"),
        new("ciscocollabhost.exe", "Webex"),
        new("atmgr.exe", "Webex"),
        new("skype.exe", "Skype"),
        new("telegram.exe", "Telegram"),
        new("signal.exe", "Signal"),
        new("viber.exe", "Viber"),
        new("phoneexperiencehost.exe", "Phone"),
        new("chrome.exe", "Chrome", IsBrowser: true),
        new("msedge.exe", "Edge", IsBrowser: true),
        new("brave.exe", "Brave", IsBrowser: true),
        new("arc.exe", "Arc", IsBrowser: true),
        new("firefox.exe", "Firefox", IsBrowser: true),
        new("opera.exe", "Opera", IsBrowser: true),
        new("vivaldi.exe", "Vivaldi", IsBrowser: true),
    ];

    private const string WebViewHost = "msedgewebview2.exe";

    private static readonly WebCalls Web = new();

    public static bool IsBrowser(string key) => KnownApps.Any(app => app.IsBrowser && app.Label == key);

    public static IReadOnlyList<DetectedCall> CurrentCalls()
    {
        var recording = MicrophoneUse.ProcessesRecording();
        if (recording.Count == 0) return [];
        var processes = ProcessTable.Snapshot();
        return [.. TestCalls(recording, processes)
            .Concat(recording.Select(processId => CallIn(processId, processes)).OfType<DetectedCall>())
            .DistinctBy(call => call.Identity.Key)];
    }

    public static string? LabelForWindowTitles(IEnumerable<string> titles) => WebCalls.MeetingIn(titles);

    public static IReadOnlyList<string> PageTitles(string executableName, bool withPopUps) =>
        WindowTitles.OfProcesses(ProcessTable.Snapshot().WithName(executableName).ToHashSet(), withPopUps);

    private static IEnumerable<DetectedCall> TestCalls(IReadOnlySet<uint> recording, ProcessTable processes)
    {
        if (Environment.GetEnvironmentVariable("DSREC_DETECT_PROCESS") is not { Length: > 0 } test) yield break;
        foreach (var processId in recording)
        {
            if (processes.Name(processId) is { } name && SameExecutable(name, test))
            {
                yield return new DetectedCall(new CallIdentity("Test", "Test", name, RecordingChoice.Record), new AudioSource.Application(processId, name));
            }
        }
    }

    private static DetectedCall? CallIn(uint processId, ProcessTable processes)
    {
        if (OwningApp(processId, processes) is not { } owner) return UnknownApp(processId, processes);
        var (app, root) = owner;
        var identity = app.IsBrowser
            ? Web.Identify(app.Label, app.ExecutableName, TitlesOf(app.ExecutableName, processes), DateTimeOffset.Now)
            : new CallIdentity(app.Label, app.Label, app.ExecutableName, RecordingChoice.Record);
        return new DetectedCall(identity, new AudioSource.Application(root, app.ExecutableName));
    }

    private static DetectedCall? UnknownApp(uint processId, ProcessTable processes)
    {
        var line = processes.SelfAndAncestors(processId)
            .Select(id => (Id: id, Name: processes.Name(id) ?? ""))
            .SkipWhile(process => SameExecutable(process.Name, WebViewHost))
            .ToList();
        if (line.Count == 0 || line[0].Name.Length == 0) return null;
        var name = line[0].Name;
        var root = line.TakeWhile(process => SameExecutable(process.Name, name)).Last().Id;
        if (ProgramDescription.Of(root, name) is not { IsPartOfWindows: false } program) return null;
        return new DetectedCall(
            new CallIdentity(name.ToLowerInvariant(), program.Name, name, null), new AudioSource.Application(root, name));
    }

    private static (KnownApp App, uint RootProcessId)? OwningApp(uint processId, ProcessTable processes)
    {
        KnownApp? app = null;
        uint root = 0;
        foreach (var candidate in processes.SelfAndAncestors(processId))
        {
            var name = processes.Name(candidate);
            if (name is null) break;
            if (app is null)
            {
                app = KnownApps.FirstOrDefault(known => SameExecutable(name, known.ExecutableName));
                if (app is not null) root = candidate;
            }
            else if (SameExecutable(name, app.ExecutableName))
            {
                root = candidate;
            }
            else
            {
                break;
            }
        }
        return app is null ? null : (app, root);
    }

    private static IReadOnlyList<string> TitlesOf(string executableName, ProcessTable processes) =>
        WindowTitles.OfProcesses(processes.WithName(executableName).ToHashSet());

    private static bool SameExecutable(string name, string other)
    {
        static string Bare(string value) =>
            value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? value[..^4] : value;
        return string.Equals(Bare(name), Bare(other), StringComparison.OrdinalIgnoreCase);
    }
}
