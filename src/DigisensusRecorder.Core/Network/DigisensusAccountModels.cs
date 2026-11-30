using System.Globalization;
using System.Text.Json;

namespace DigisensusRecorder.Core;

public abstract record AccountState
{
    private AccountState()
    {
    }

    public sealed record SignedOut : AccountState;

    public sealed record Sending : AccountState;

    public sealed record Waiting(string Email, DateTimeOffset Expires) : AccountState;

    public sealed record SignedIn(string Email) : AccountState;
}

public sealed record AccountTrial(int Calls, double AudioSeconds)
{
    public int CallsUsed { get; init; }
    public double AudioSecondsUsed { get; init; }
    public bool Ended { get; init; }

    public bool HasEnded => Ended || CallsUsed >= Calls || AudioSecondsUsed >= AudioSeconds;

    public int CallsLeft => HasEnded ? 0 : Calls - CallsUsed;

    public IReadOnlyDictionary<string, object?> Json => new Dictionary<string, object?>
    {
        ["calls"] = Calls,
        ["calls_used"] = CallsUsed,
        ["audio_seconds"] = AudioSeconds,
        ["audio_seconds_used"] = AudioSecondsUsed,
        ["ended"] = Ended,
    };

    public static AccountTrial? From(JsonElement? json)
    {
        if (json is not { ValueKind: JsonValueKind.Object } written) return null;
        if (Whole(written, "calls") is not { } calls || Amount(written, "audio_seconds") is not { } audioSeconds) return null;
        return new AccountTrial(calls, audioSeconds)
        {
            CallsUsed = Whole(written, "calls_used") ?? 0,
            AudioSecondsUsed = Amount(written, "audio_seconds_used") ?? 0,
            Ended = written.Flag("ended") ?? false,
        };
    }

    private static double? Amount(JsonElement written, string key) =>
        written.Member(key) is { ValueKind: JsonValueKind.Number } number ? number.GetDouble() : null;

    private static int? Whole(JsonElement written, string key) =>
        Amount(written, key) is { } number && Math.Abs(number) < int.MaxValue ? (int)number : null;
}

public abstract record TrialStart
{
    private TrialStart()
    {
    }

    public sealed record Started : TrialStart;

    public sealed record Refused(string Message) : TrialStart;

    public sealed record Failed(string Message) : TrialStart;
}

public sealed record ReferralLot(double Remaining, DateTimeOffset ExpiresAt);

public sealed record AccountBalance(double Free, double DailyFree, DateTimeOffset? ResetsAt, bool CanSpend)
{
    public double Referral { get; init; }
    public ValueList<ReferralLot> ReferralLots { get; init; } = [];
}

public sealed record ReferralFriend(string Masked, string Status, DateTimeOffset CreatedAt)
{
    public string Id => string.Create(CultureInfo.InvariantCulture, $"{Masked}-{CreatedAt.ToUnixTimeMilliseconds() / 1000.0}");
}

public sealed record AccountReferral(
    bool Agreed,
    string TermsVersion,
    Uri? TermsURL,
    double Reward,
    int MaxPerYear,
    string? Code,
    Uri? Link,
    ValueList<ReferralFriend> Friends);

public sealed class AccountError : Exception
{
    private AccountError(string message, bool isUnexpected) : base(message) => IsUnexpected = isUnexpected;

    public bool IsUnexpected { get; }

    public static AccountError Server(string message) => new(message, isUnexpected: false);

    public static AccountError Unexpected() => new(L.T("The Digisensus service sent an unexpected answer."), isUnexpected: true);
}
