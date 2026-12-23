namespace DigisensusRecorder.Core;

public sealed class WebCalls
{
    public const string KeyPrefix = "web:";

    private static readonly TimeSpan SessionGap = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan Settling = TimeSpan.FromSeconds(10);

    private static readonly (string Keyword, string Label)[] Meetings =
    [
        ("Meet", "Meet"), ("Zoom", "Zoom"), ("Microsoft Teams", "Teams"), ("Whereby", "Whereby"),
        ("Jitsi", "Jitsi"), ("Webex", "Webex"), ("Slack", "Slack"), ("Discord", "Discord"),
    ];

    private static readonly string[] NeverCalls = ["YouTube", "Google Search", "Google Translate", "Google Docs"];

    private readonly Dictionary<string, Session> sessions = [];
    private readonly Lock gate = new();

    private sealed record Session(CallIdentity Call, DateTimeOffset Began, DateTimeOffset Seen);

    public static string? MeetingIn(IEnumerable<string> titles)
    {
        var candidates = titles.Where(title => PageThatNeverCalls(title) is null).ToList();
        return Meetings.FirstOrDefault(meeting => candidates.Exists(title => title.Contains(meeting.Keyword, StringComparison.Ordinal))).Label;
    }

    public CallIdentity Identify(string browser, string app, IReadOnlyList<string> titles, DateTimeOffset now)
    {
        lock (gate)
        {
            var known = sessions.TryGetValue(app, out var session) && now - session.Seen <= SessionGap ? session : null;
            var call = known is not null && (IsMeeting(known.Call) || now - known.Began > Settling)
                ? known.Call : Named(browser, app, titles);
            sessions[app] = new Session(call, known?.Began ?? now, now);
            return call;
        }
    }

    private static bool IsMeeting(CallIdentity call) =>
        call.Key.StartsWith(KeyPrefix, StringComparison.Ordinal) && call.Usual == RecordingChoice.Record;

    private static CallIdentity Named(string browser, string app, IReadOnlyList<string> titles)
    {
        if (MeetingIn(titles) is { } meeting) return new CallIdentity(KeyPrefix + meeting, meeting, app, RecordingChoice.Record);
        if (titles.Count > 0 && PageThatNeverCalls(titles[0]) is { } page)
        {
            return new CallIdentity(KeyPrefix + page, page, app, RecordingChoice.Never);
        }
        return new CallIdentity(browser, browser, app, titles.Count == 0 ? RecordingChoice.Record : null);
    }

    private static string? PageThatNeverCalls(string title) =>
        Array.Find(NeverCalls, page => title.Contains(page, StringComparison.Ordinal))
        ?? (title.StartsWith("Google - ", StringComparison.Ordinal) || title.StartsWith("Google \u2014 ", StringComparison.Ordinal)
            ? "Google Search" : null);
}
