using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DigisensusRecorder.Core;

public sealed partial class DigisensusAccount
{
    public const string EmailKey = "digisensusEmail";
    public const string TrialKey = "digisensusTrial";
    public const string TrialCallChosenKey = "digisensusTrialCallChosen";
    public const string TrialClosedKey = "digisensusTrialClosed";

    public static Uri PublicServer { get; } = new("https://recorder.digisensus.com");

    public static Uri DefaultServer { get; } =
        Environment.GetEnvironmentVariable("DIGISENSUS_SERVER") is { } value && Uri.TryCreate(value, UriKind.Absolute, out var url)
            ? url
            : PublicServer;

    private readonly AppHttp http;
    private readonly AppVersion appVersion;
    private readonly ISecretStore secrets;
    private readonly ISettingsStore settings;
    private readonly IMachineDescription machine;
    private readonly IAppLog log;
    private readonly TimeProvider time;
    private readonly Lock gate = new();

    private AccountState state = new AccountState.SignedOut();
    private AccountBalance? balance;
    private AccountReferral? referral;
    private Uri? referralTermsURL;
    private double referralReward = 5;
    private string? referralTermsVersion;
    private string pendingInviteCode = "";
    private string? message;
    private IReadOnlyDictionary<string, IReadOnlyList<string>> models = new Dictionary<string, IReadOnlyList<string>>();
    private string? token;
    private CancellationTokenSource? signIn;
    private AccountTrial? trial;
    private bool trialIsOffered;
    private AccountTrial offeredTrial = new(3, 10800);
    private bool trialOfferIsKnown;

    public DigisensusAccount(
        AppHttp http, AppVersion appVersion, ISecretStore secrets, ISettingsStore settings, IMachineDescription machine,
        Uri? server = null, IAppLog? log = null, TimeProvider? time = null)
    {
        this.http = http;
        this.appVersion = appVersion;
        this.secrets = secrets;
        this.settings = settings;
        this.machine = machine;
        this.log = log ?? NoLog.Instance;
        this.time = time ?? TimeProvider.System;
        Server = server ?? DefaultServer;
        TokenAccount = TokenAccountFor(Server);
        token = secrets.Get(TokenAccount);
        if (token is not null && settings.GetString(EmailKey) is { } email)
        {
            state = new AccountState.SignedIn(email);
            if (!settings.GetBool(TrialClosedKey)) settings.Set(TrialClosedKey, true);
        }
        else if (AccountTrial.From(settings.Get(TrialKey)) is { } stored && (token is not null || stored.HasEnded))
        {
            trial = stored;
        }
    }

    public Uri Server { get; }

    public string TokenAccount { get; }

    public Uri TermsURL => Address("tos");

    public Uri PrivacyURL => Address("privacy");

    public Uri DefaultReferralTermsURL => Address("referral-terms");

    public event Action? Changed;

    public AccountState State => Locked(() => state);

    public AccountBalance? Balance => Locked(() => balance);

    public AccountReferral? Referral => Locked(() => referral);

    public Uri? ReferralTermsURL => Locked(() => referralTermsURL);

    public double ReferralReward => Locked(() => referralReward);

    public string? Message => Locked(() => message);

    public IReadOnlyDictionary<string, IReadOnlyList<string>> Models => Locked(() => models);

    public bool IsSignedIn => State is AccountState.SignedIn;

    public AccountTrial? Trial => Locked(() => trial);

    public bool TrialIsOffered => Locked(() => trialIsOffered);

    public string? DeviceToken => Locked(() => state is AccountState.SignedIn || trial is not null ? token : null);

    private string? AccountToken => Locked(() => state is AccountState.SignedIn ? token : null);

    public bool TrialIsRunning => Locked(() => state is not AccountState.SignedIn && trial is { HasEnded: false });

    public bool TrialHasEnded => Locked(() => state is not AccountState.SignedIn && trial is { HasEnded: true });

    public int TrialCallsLeft => Locked(() => state is AccountState.SignedIn ? 0 : trial?.CallsLeft ?? 0);

    public bool OffersTrial =>
        Locked(() => trialIsOffered && trial is null && state is not AccountState.SignedIn) && !settings.GetBool(TrialClosedKey);

    public bool TranscribesNewCallsByItself => IsSignedIn || (TrialIsRunning && settings.GetBool(TrialCallChosenKey));

    public bool InvitesAreOpen => Locked(() => state is AccountState.SignedIn && referral is { Reward: > 0, MaxPerYear: > 0 });

    public string? SpendingBlock
    {
        get
        {
            if (Balance is not { CanSpend: false } current) return null;
            if (current.ResetsAt is not { } resets || resets <= time.GetUtcNow()) return null;
            return L.T("Today's free Digisensus credit is used up. It renews at {0}.", DateText.ShortTime(resets));
        }
    }

    public static string TokenAccountFor(Uri server)
    {
        if (server.AbsoluteUri == PublicServer.AbsoluteUri) return "digisensus-device-token";
        var explicitPort = ExplicitPort().Match(server.OriginalString);
        var port = explicitPort.Success ? explicitPort.Groups[1].Value : "0";
        return $"digisensus-device-token.{server.DnsSafeHost}-{port}";
    }

    public static string Credit(double amount) => amount.ToString("N2", CultureInfo.CurrentCulture) + " D";

    public string Model(string kind, string fallback) =>
        Models.TryGetValue(kind, out var offered) && offered.Count > 0 ? offered[0] : fallback;

    public void NoteTrialCallChosen()
    {
        if (TrialIsRunning) settings.Set(TrialCallChosenKey, true);
    }

    public Task CheckTrialAsync(CancellationToken cancellation = default) =>
        Trial is not null && !IsSignedIn ? RefreshAsync(cancellation) : LoadTrialOfferAsync(cancellation);

    public async Task LoadTrialOfferAsync(CancellationToken cancellation = default)
    {
        if (Locked(() => trialOfferIsKnown || trial is not null || state is AccountState.SignedIn)) return;
        if (settings.GetBool(TrialClosedKey)) return;
        try
        {
            var config = await CallAsync(HttpMethod.Get, "v1/auth/config", namesDevice: false, cancellation: cancellation);
            if (config.Status == 200) ReadConfig(config.Json);
        }
        catch (HttpRequestException)
        {
        }
    }

    public async Task<TrialStart> StartTrialAsync(CancellationToken cancellation = default)
    {
        try
        {
            var reply = await RequestTrialAsync(cancellation);
            if (reply.Status == 409 && reply.Code == "tos_outdated") reply = await RequestTrialAsync(cancellation);
            if (reply.Status == 201 && reply.Json.Str("api_token") is { } granted && AccountTrial.From(reply.Json.Member("trial")) is { } started)
            {
                secrets.SetOrDelete(TokenAccount, granted);
                settings.Remove(TrialCallChosenKey);
                settings.Set(TrialKey, started.Json);
                Change(() =>
                {
                    token = granted;
                    trial = started;
                });
                log.Write("started the free calls");
                await RefreshAsync(cancellation);
                return new TrialStart.Started();
            }
            var refusal = reply.Message ?? AccountError.Unexpected().Message;
            switch (reply.Code)
            {
                case "trial_used":
                    Keep(Locked(() => offeredTrial) with { Ended = true });
                    break;
                case "has_account":
                    settings.Set(TrialClosedKey, true);
                    Change(() => trialIsOffered = false);
                    break;
                case "trial_unavailable":
                    Change(() => trialIsOffered = false);
                    break;
                case "too_many_requests" or "device_required":
                    break;
                default:
                    return new TrialStart.Failed(refusal);
            }
            return new TrialStart.Refused(refusal);
        }
        catch (Exception error) when (error is AccountError or HttpRequestException or IOException)
        {
            return new TrialStart.Failed(error.Message);
        }
    }

    public void EndTrial()
    {
        if (Locked(() => state is AccountState.SignedIn ? null : trial) is not { Ended: false } current) return;
        Keep(current with { Ended = true });
        log.Write("the free calls are used up");
    }

    private async Task<Reply> RequestTrialAsync(CancellationToken cancellation)
    {
        var config = await CallAsync(HttpMethod.Get, "v1/auth/config", cancellation: cancellation);
        if (config.Json.Str("tos_version") is not { } terms) throw AccountError.Unexpected();
        ReadConfig(config.Json);
        var body = new Dictionary<string, object?> { ["tos_version"] = terms, ["device_name"] = machine.DeviceName };
        return await CallAsync(HttpMethod.Post, "v1/trial", body: body, cancellation: cancellation);
    }

    private void Keep(AccountTrial kept)
    {
        settings.Set(TrialKey, kept.Json);
        Change(() => trial = kept);
    }

    private void ReadConfig(JsonElement json)
    {
        ReadReferralConfig(json);
        var offer = json.Obj("trial");
        Change(() =>
        {
            trialIsOffered = offer?.Flag("available") ?? false;
            offeredTrial = AccountTrial.From(offer) ?? offeredTrial;
            trialOfferIsKnown = true;
        });
    }

    public async Task RegisterAsync(string email, string referralCode = "")
    {
        var address = email.Trim();
        var code = referralCode.Trim();
        var attempt = new CancellationTokenSource();
        Change(() =>
        {
            pendingInviteCode = code;
            signIn?.Cancel();
            signIn = attempt;
            state = new AccountState.Sending();
            message = null;
        });
        var cancellation = attempt.Token;
        try
        {
            var config = await CallAsync(HttpMethod.Get, "v1/auth/config", cancellation: cancellation);
            if (config.Json.Str("tos_version") is not { } terms) throw AccountError.Unexpected();
            ReadConfig(config.Json);
            var body = new Dictionary<string, object?>
            {
                ["email"] = address,
                ["tos_version"] = terms,
                ["device_name"] = machine.DeviceName,
            };
            if (code.Length > 0)
            {
                body["referral_code"] = code;
                body["referral_terms_version"] = Locked(() => referralTermsVersion) ?? "";
            }
            var reply = await CallAsync(HttpMethod.Post, "v1/auth/register", body: body, cancellation: cancellation);
            if (reply.Status != 201 || reply.Json.Str("registration_id") is not { } id || reply.Json.Str("poll_secret") is not { } secret)
            {
                throw AccountError.Server(reply.Message ?? L.T("Couldn't start signing in ({0}).", reply.Status));
            }
            var expires = (reply.Json.Str("expires_at") is { } stamp ? DateText.ParseInternet(stamp) : null)
                ?? time.GetUtcNow().AddSeconds(1800);
            var interval = Math.Max(reply.Json.Num("poll_interval") ?? 2, 1);
            Change(() =>
            {
                if (!cancellation.IsCancellationRequested) state = new AccountState.Waiting(address, expires);
            });
            await PollAsync(id, secret, address, expires, interval, cancellation);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception error) when (error is AccountError or HttpRequestException)
        {
            if (cancellation.IsCancellationRequested) return;
            Change(() =>
            {
                state = new AccountState.SignedOut();
                message = error.Message;
            });
        }
    }

    public Task ResendAsync(string email) => RegisterAsync(email, Locked(() => pendingInviteCode));

    public void Cancel() =>
        Change(() =>
        {
            signIn?.Cancel();
            signIn = null;
            state = new AccountState.SignedOut();
            message = null;
        });

    private async Task PollAsync(string id, string secret, string email, DateTimeOffset expires, double interval, CancellationToken cancellation)
    {
        while (time.GetUtcNow() < expires.AddSeconds(30))
        {
            await Task.Delay(TimeSpan.FromSeconds(interval), time, cancellation);
            Reply reply;
            try
            {
                reply = await CallAsync(HttpMethod.Post, $"v1/auth/registrations/{id}/poll", bearer: secret, cancellation: cancellation);
            }
            catch (HttpRequestException)
            {
                continue;
            }
            switch (reply.Status)
            {
                case 202 or 429:
                    continue;
                case 200:
                    if (reply.Json.Str("api_token") is not { } granted) throw AccountError.Unexpected();
                    var signedInAs = reply.Json.Str("email") ?? email;
                    secrets.SetOrDelete(TokenAccount, granted);
                    settings.Set(EmailKey, signedInAs);
                    settings.Set(TrialClosedKey, true);
                    settings.Remove(TrialKey);
                    settings.Remove(TrialCallChosenKey);
                    Change(() =>
                    {
                        token = granted;
                        trial = null;
                        state = new AccountState.SignedIn(signedInAs);
                        message = reply.Json.Str("referral") switch
                        {
                            "pending" => L.T("Invite accepted. You and your friend each get {0} after your first transcription of a minute or more.", Credit(referralReward)),
                            "not_eligible" => L.T("Signed in. The invite code only applies to new Digisensus users, so no referral credit this time."),
                            _ => message,
                        };
                    });
                    log.Write("signed in to Digisensus");
                    await RefreshAsync(cancellation);
                    return;
                default:
                    throw AccountError.Server(reply.Message ?? L.T("Signing in failed ({0}).", reply.Status));
            }
        }
        throw AccountError.Server(L.T("The confirmation link expired. Send a new one."));
    }

    public async Task RefreshAsync(CancellationToken cancellation = default)
    {
        if (DeviceToken is not { } bearer) return;
        try
        {
            var account = await CallAsync(HttpMethod.Get, "v1/account", bearer: bearer, cancellation: cancellation);
            if (Locked(() => token) != bearer) return;
            if (account.Status is 401 or 403)
            {
                if (IsSignedIn) ForgetToken(account.Message ?? L.T("You were signed out. Sign in again."));
                else TrialTokenWasRefused();
                return;
            }
            if (account.Status != 200) return;
            var json = account.Json;
            if (IsSignedIn)
            {
                var refreshed = new AccountBalance(
                    Free: json.Num("free_d") ?? 0,
                    DailyFree: json.Num("daily_free_d") ?? 0,
                    ResetsAt: json.Str("resets_at") is { } resets ? DateText.ParseInternet(resets) : null,
                    CanSpend: (json.Str("tier") ?? "").Length > 0)
                {
                    Referral = json.Num("referral_d") ?? 0,
                    ReferralLots = Lots(json.Member("referral_lots")),
                };
                Change(() =>
                {
                    balance = refreshed;
                    if (json.Str("email") is { } email && state is AccountState.SignedIn current && current.Email != email)
                    {
                        state = new AccountState.SignedIn(email);
                    }
                });
            }
            else if (AccountTrial.From(json.Member("trial")) is { } reported)
            {
                var known = Trial;
                var current = reported with { Ended = reported.Ended || known?.Ended == true };
                if (current != known) Keep(current);
            }

            var list = await CallAsync(HttpMethod.Get, "v1/models", bearer: bearer, cancellation: cancellation);
            if (Locked(() => token) != bearer) return;
            var byKind = new Dictionary<string, List<string>>();
            foreach (var model in list.Json.Objs("data") ?? [])
            {
                if (model.Str("id") is not { } id || model.Str("kind") is not { } kind) continue;
                if (!byKind.TryGetValue(kind, out var ids)) byKind[kind] = ids = [];
                ids.Add(id);
            }
            Change(() => models = byKind.ToDictionary(entry => entry.Key, entry => (IReadOnlyList<string>)entry.Value));
        }
        catch (HttpRequestException error)
        {
            log.Write($"account refresh failed: {Log.Describe(error)}");
        }
    }

    private void TrialTokenWasRefused()
    {
        secrets.Delete(TokenAccount);
        Change(() =>
        {
            token = null;
            models = new Dictionary<string, IReadOnlyList<string>>();
        });
        EndTrial();
    }

    public async Task RefreshReferralAsync(CancellationToken cancellation = default)
    {
        if (AccountToken is not { } bearer) return;
        Reply reply;
        try
        {
            reply = await CallAsync(HttpMethod.Get, "v1/referral", bearer: bearer, cancellation: cancellation);
        }
        catch (HttpRequestException)
        {
            return;
        }
        if (reply.Status != 200) return;
        Change(() =>
        {
            if (state is AccountState.SignedIn && token == bearer) referral = ReferralFrom(reply.Json);
        });
    }

    public async Task AgreeToReferralTermsAsync(CancellationToken cancellation = default)
    {
        if (AccountToken is not { } bearer) return;
        try
        {
            var version = Locked(() => referral?.TermsVersion ?? referralTermsVersion);
            if (version is null)
            {
                var config = await CallAsync(HttpMethod.Get, "v1/auth/config", cancellation: cancellation);
                ReadReferralConfig(config.Json);
                version = Locked(() => referralTermsVersion) ?? "";
            }
            var reply = await CallAsync(HttpMethod.Post, "v1/referral/agree", bearer: bearer,
                body: new Dictionary<string, object?> { ["terms_version"] = version }, cancellation: cancellation);
            if (reply.Status == 400 && reply.Json.Obj("error")?.Str("code") == "referral_terms_outdated"
                && (reply.Json.Str("terms_version") ?? reply.Json.Obj("error")?.Str("terms_version")) is { } current)
            {
                Change(() => referralTermsVersion = current);
                reply = await CallAsync(HttpMethod.Post, "v1/referral/agree", bearer: bearer,
                    body: new Dictionary<string, object?> { ["terms_version"] = current }, cancellation: cancellation);
            }
            if (reply.Status != 200) throw AccountError.Server(reply.Message ?? L.T("Couldn't get an invite link ({0}).", reply.Status));
            Change(() =>
            {
                if (state is AccountState.SignedIn && token == bearer) referral = ReferralFrom(reply.Json);
            });
        }
        catch (Exception error) when (error is AccountError or HttpRequestException)
        {
            Change(() => message = error.Message);
        }
    }

    public async Task SignOutAsync()
    {
        if (AccountToken is not { } bearer) return;
        ForgetToken(Message);
        try
        {
            await CallAsync(HttpMethod.Delete, "v1/auth/token", bearer: bearer);
        }
        catch (HttpRequestException)
        {
        }
    }

    public async Task DeleteAccountAsync(CancellationToken cancellation = default)
    {
        if (AccountToken is not { } bearer) return;
        try
        {
            var reply = await CallAsync(HttpMethod.Delete, "v1/account", bearer: bearer, cancellation: cancellation);
            if (reply.Status != 204)
            {
                Change(() => message = reply.Message ?? L.T("Couldn't delete the account ({0}).", reply.Status));
                return;
            }
            ForgetToken(L.T("Your Digisensus account was deleted."));
        }
        catch (HttpRequestException error)
        {
            Change(() => message = error.Message);
        }
    }

    private void ReadReferralConfig(JsonElement json)
    {
        if (json.Obj("referral") is not { } info) return;
        Change(() =>
        {
            referralTermsVersion = info.Str("terms_version");
            referralTermsURL = info.Str("terms_url") is { } address ? ServerAddress.Web(address) : null;
            referralReward = info.Num("reward_d") ?? referralReward;
        });
    }

    private AccountReferral ReferralFrom(JsonElement json)
    {
        var friends = (json.Objs("referrals") ?? []).Select(item =>
            item.Str("friend") is { } masked && item.Str("status") is { } status
                ? new ReferralFriend(masked, status,
                    (item.Str("created_at") is { } created ? DateText.ParseInternet(created) : null) ?? time.GetUtcNow())
                : null).OfType<ReferralFriend>();
        return new AccountReferral(
            Agreed: json.Flag("agreed") ?? false,
            TermsVersion: json.Str("terms_version") ?? "",
            TermsURL: json.Str("terms_url") is { } terms ? ServerAddress.Web(terms) : null,
            Reward: json.Num("reward_d") ?? 5,
            MaxPerYear: (int)(json.Int("max_per_year") ?? 20),
            Code: json.Str("code"),
            Link: json.Str("link") is { } link ? ServerAddress.Web(link) : null,
            Friends: friends.ToValueList());
    }

    private static ValueList<ReferralLot> Lots(JsonElement? value) =>
        (JsonRead.AsObjects(value) ?? []).Select(lot =>
            lot.Num("remaining_d") is { } remaining && lot.Str("expires_at") is { } stamp && DateText.ParseInternet(stamp) is { } expires
                ? new ReferralLot(remaining, expires)
                : null).OfType<ReferralLot>().OrderBy(lot => lot.ExpiresAt).ToValueList();

    private void ForgetToken(string? notice)
    {
        secrets.Delete(TokenAccount);
        settings.Remove(EmailKey);
        Change(() =>
        {
            token = null;
            balance = null;
            models = new Dictionary<string, IReadOnlyList<string>>();
            referral = null;
            pendingInviteCode = "";
            state = new AccountState.SignedOut();
            message = notice;
        });
    }

    private sealed record Reply(int Status, JsonElement Json)
    {
        public string? Message => Json.Obj("error")?.Str("message");

        public string? Code => Json.Obj("error")?.Str("code");
    }

    private async Task<Reply> CallAsync(
        HttpMethod method, string path, string? bearer = null, Dictionary<string, object?>? body = null,
        bool namesDevice = true, CancellationToken cancellation = default)
    {
        using var request = new HttpRequestMessage(method, Address(path));
        if (bearer is not null) request.SetHeader("Authorization", $"Bearer {bearer}");
        appVersion.Tag(request, withDevice: namesDevice);
        if (body is not null)
        {
            request.Content = new ByteArrayContent(Encoding.UTF8.GetBytes(JsonText.Compact(body)));
            request.Content.Headers.TryAddWithoutValidation("Content-Type", "application/json");
        }
        var reply = await http.SendAsync(request, TimeSpan.FromSeconds(20), cancellation);
        return new Reply(reply.Status, JsonRead.Object(reply.Body) ?? JsonRead.EmptyObject);
    }

    private Uri Address(string path) => new(Server.AbsoluteUri.TrimEnd('/') + "/" + path);

    private T Locked<T>(Func<T> read)
    {
        lock (gate) return read();
    }

    private void Change(Action change)
    {
        lock (gate) change();
        Changed?.Invoke();
    }

    [GeneratedRegex(@"^[^/]*//[^/?#]*:(\d+)(?:[/?#]|$)")]
    private static partial Regex ExplicitPort();
}
