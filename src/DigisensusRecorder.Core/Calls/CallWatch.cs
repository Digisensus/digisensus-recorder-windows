namespace DigisensusRecorder.Core;

public sealed class CallWatch(CallRules rules)
{
    private const int SteadyPolls = 3;

    private Dictionary<string, int> streaks = [];

    public CallNews Follow(IReadOnlyList<CallIdentity> calls, CallIdentity? recorded, bool isIdle, DateTimeOffset now)
    {
        streaks = calls.ToDictionary(call => call.Key, call => streaks.GetValueOrDefault(call.Key) + 1);
        foreach (var call in calls.Where(call => streaks[call.Key] == SteadyPolls && rules.ChoiceFor(call) is not null))
        {
            rules.NoteUse(call, now);
        }
        var unknown = isIdle ? calls.FirstOrDefault(call => IsSteady(call) && rules.ChoiceFor(call) is null) : null;
        if (unknown is not null) rules.NoteUse(unknown, now);
        var ongoing = recorded is null ? Wanted(calls) : rules.Continuation(recorded, calls);
        return new CallNews(ongoing, ongoing is not null && IsSteady(ongoing), unknown);
    }

    private CallIdentity? Wanted(IReadOnlyList<CallIdentity> calls)
    {
        var wanted = calls.Where(call => rules.ChoiceFor(call) == RecordingChoice.Record).ToList();
        return wanted.Find(IsSteady) ?? wanted.FirstOrDefault();
    }

    private bool IsSteady(CallIdentity call) => streaks.GetValueOrDefault(call.Key) >= SteadyPolls;
}
