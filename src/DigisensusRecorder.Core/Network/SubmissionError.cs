namespace DigisensusRecorder.Core;

public sealed class SubmissionError : Exception
{
    private SubmissionError(string message, int status = 0) : base(message)
    {
        Status = status;
    }

    public int Status { get; }

    public static string Interrupted => L.T("Submitting was interrupted. Try again.");

    public static SubmissionError Stopped() => new(Interrupted);

    public static SubmissionError NotSetUp() => new(L.T("Set up the endpoint in Settings › Submit Calls first."));

    public static SubmissionError TooLarge(long limit) =>
        new(L.T("This recording is too large to submit. The limit is {0} MB.", limit / 1_000_000));

    public static SubmissionError Refused(int status, string detail) => new(
        detail.Length == 0 ? L.T("The endpoint answered {0}.", status) : L.T("The endpoint answered {0}: {1}", status, detail), status);

    public static bool MayPass(Exception error) => error switch
    {
        SubmissionError refused => refused.Status is 429 or 503,
        HttpRequestException failed => failed.HttpRequestError is HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError,
        _ => false,
    };
}
