namespace DigisensusRecorder.Capture;

public abstract record AudioSource
{
    public sealed record Application(uint ProcessId, string ExecutableName) : AudioSource;

    public sealed record SystemAudio : AudioSource;
}

public sealed record DetectedCall(string Label, AudioSource Source);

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

    private static readonly (string Keyword, string Label)[] WebMeetings =
    [
        ("Meet", "Meet"), ("Zoom", "Zoom"), ("Microsoft Teams", "Teams"), ("Whereby", "Whereby"),
        ("Jitsi", "Jitsi"), ("Webex", "Webex"), ("Slack", "Slack"), ("Discord", "Discord"),
    ];

    public static DetectedCall? CurrentCall()
    {
        var recording = MicrophoneUse.ProcessesRecording();
        if (recording.Count == 0) return null;
        var processes = ProcessTable.Snapshot();

        if (Environment.GetEnvironmentVariable("DSREC_DETECT_PROCESS") is { Length: > 0 } test)
        {
            foreach (var processId in recording)
            {
                var name = processes.Name(processId);
                if (name is not null && SameExecutable(name, test))
                {
                    return new DetectedCall("Test", new AudioSource.Application(processId, name));
                }
            }
        }

        foreach (var processId in recording)
        {
            if (OwningApp(processId, processes) is not { } owner) continue;
            var label = owner.App.IsBrowser
                ? WebMeetingLabel(owner.App.ExecutableName, processes) ?? owner.App.Label
                : owner.App.Label;
            return new DetectedCall(label, new AudioSource.Application(owner.RootProcessId, owner.App.ExecutableName));
        }
        return null;
    }

    public static string? LabelForWindowTitles(IEnumerable<string> titles)
    {
        var all = titles.ToList();
        foreach (var (keyword, label) in WebMeetings)
        {
            if (all.Any(title => title.Contains(keyword, StringComparison.Ordinal))) return label;
        }
        return null;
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

    private static string? WebMeetingLabel(string executableName, ProcessTable processes) =>
        LabelForWindowTitles(WindowTitles.OfProcesses(processes.WithName(executableName).ToHashSet()));

    private static bool SameExecutable(string name, string other)
    {
        static string Bare(string value) =>
            value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? value[..^4] : value;
        return string.Equals(Bare(name), Bare(other), StringComparison.OrdinalIgnoreCase);
    }
}
