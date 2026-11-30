namespace DigisensusRecorder.Core;

public abstract record TrialStatus
{
    private TrialStatus()
    {
    }

    public sealed record Offer(int CallsWaiting) : TrialStatus;

    public sealed record Running(int CallsLeft, int Of) : TrialStatus;

    public sealed record Ended : TrialStatus;

    public static TrialStatus? For(AIService service, bool signedIn, AccountTrial? trial, bool offered, int callsWaiting)
    {
        if (signedIn || service == AIService.Own) return null;
        if (trial is { HasEnded: true }) return new Ended();
        if (trial is not null) return service == AIService.Digisensus ? new Running(trial.CallsLeft, trial.Calls) : null;
        return offered ? new Offer(callsWaiting) : null;
    }

    public string Title => this switch
    {
        Offer { CallsWaiting: > 0 } offer => L.T("{0} calls waiting for a transcript", offer.CallsWaiting),
        Offer => L.T("Transcripts and summaries, free"),
        Running => L.T("Free trial"),
        _ => L.T("Free calls used"),
    };

    public string Detail => this switch
    {
        Offer => L.T("Try 3 calls free"),
        Running running => L.T("{0} of {1} calls left · Sign in to keep it free", running.CallsLeft, running.Of),
        _ => L.T("Sign in: 3 hours a day, free"),
    };

    public bool IsOffer => this is Offer;

    public bool OpensPrompt => this is not Running;
}
