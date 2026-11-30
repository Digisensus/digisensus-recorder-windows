namespace DigisensusRecorder.Core;

public sealed class SummaryError : Exception
{
    public enum Kind
    {
        BadServerURL,
        Server,
        EmptyAnswer,
        CutOff,
        Declined,
        TrialEnded,
    }

    private SummaryError(Kind reason, string message, int status = 0, string detail = "") : base(message)
    {
        Reason = reason;
        Status = status;
        Detail = detail;
    }

    public Kind Reason { get; }

    public int Status { get; }

    public string Detail { get; }

    public static SummaryError BadServerURL() => new(Kind.BadServerURL, L.T("The summary server address isn't a valid URL."));

    public static SummaryError Server(int code, string detail) => new(Kind.Server,
        AIProviderExtensions.ExplainsRefusal(code) ? detail : L.T("The summary server answered {0}: {1}", code, detail),
        code, detail);

    public static SummaryError EmptyAnswer() => new(Kind.EmptyAnswer, L.T("The summary server returned no usable text."));

    public static SummaryError CutOff() => new(Kind.CutOff, L.T("The summary model stopped before finishing its answer."));

    public static SummaryError TrialEnded(string detail) => new(Kind.TrialEnded, detail, detail: detail);

    public static SummaryError Declined() => new(Kind.Declined, L.T("The model declined to summarise this call."));
}
