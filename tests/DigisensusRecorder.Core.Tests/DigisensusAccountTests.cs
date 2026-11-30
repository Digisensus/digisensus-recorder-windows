namespace DigisensusRecorder.Core.Tests;

public class DigisensusAccountTests : IDisposable
{
    private const string Config = """{"tos_version":"2026-11-23","referral":{"terms_version":"r1","terms_url":"https://recorder.example/referral-terms","reward_d":7.5}}""";
    private const string Models = """{"data":[{"id":"parakeet-lt","kind":"transcription"},{"id":"whisper-lt","kind":"transcription"},{"id":"chat-x","kind":"chat"}]}""";

    private readonly World world = new();

    public void Dispose() => world.Dispose();

    private DigisensusAccount SignedIn()
    {
        var account = world.Account();
        world.Secrets.Set(account.TokenAccount, "drk_saved");
        world.Settings.Set(DigisensusAccount.EmailKey, "user@example.com");
        return world.Account();
    }

    [Fact]
    public async Task SigningInPollsUntilTheLinkIsConfirmedAndKeepsTheToken()
    {
        var polls = 0;
        world.Network.Route(request => request.Url.AbsolutePath switch
        {
            "/v1/auth/config" => new Answer(200, Config),
            "/v1/auth/register" => new Answer(201, """{"registration_id":"reg1","poll_secret":"sec","expires_at":"2099-01-01T00:00:00.5Z","poll_interval":3}"""),
            "/v1/auth/registrations/reg1/poll" => ++polls < 3
                ? new Answer(polls == 1 ? 202 : 429, "{}")
                : new Answer(200, """{"api_token":"drk_new","email":"User@Example.com","referral":"pending"}"""),
            "/v1/account" => new Answer(200, """{"email":"user@example.com","free_d":1.5,"daily_free_d":2,"tier":"free","referral_d":5,"referral_lots":[{"remaining_d":2,"expires_at":"2027-06-01T00:00:00Z"},{"remaining_d":3,"expires_at":"2027-01-01T00:00:00Z"},{"remaining_d":1}]}"""),
            "/v1/models" => new Answer(200, Models),
            _ => null,
        });
        var account = world.Account();
        var states = new List<AccountState>();
        account.Changed += () => states.Add(account.State);
        Assert.False(account.IsSignedIn);

        await account.RegisterAsync(" user@example.com\n", " FRIEND1 ");

        Assert.Equal(new AccountState.SignedIn("user@example.com"), account.State);
        Assert.Contains(new AccountState.Sending(), states);
        Assert.Contains(states, state => state is AccountState.Waiting { Email: "user@example.com" } waiting
            && waiting.Expires == new DateTimeOffset(2099, 1, 1, 0, 0, 0, 500, TimeSpan.Zero));
        Assert.Equal("drk_new", account.DeviceToken);
        Assert.Equal("digisensus-device-token.recorder.example-0", account.TokenAccount);
        Assert.Equal("drk_new", world.Secrets.Get(account.TokenAccount));
        Assert.Equal("User@Example.com", world.Settings.GetString(DigisensusAccount.EmailKey));
        Assert.Equal($"Invite accepted. You and your friend each get {DigisensusAccount.Credit(7.5)} after your first transcription of a minute or more.", account.Message);
        Assert.Equal([3, 3, 3], world.Time.Waits.Select(wait => wait.TotalSeconds));
        Assert.Equal(new AccountBalance(1.5, 2, null, true)
        {
            Referral = 5,
            ReferralLots = [new ReferralLot(3, new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero)), new ReferralLot(2, new DateTimeOffset(2027, 6, 1, 0, 0, 0, TimeSpan.Zero))],
        }, account.Balance);
        Assert.Equal("parakeet-lt", account.Model("transcription", fallback: "whisper-lt"));
        Assert.Equal("embed-lt", account.Model("embedding", fallback: "embed-lt"));
        Assert.Equal(new Uri("https://recorder.example/referral-terms"), account.ReferralTermsURL);
        Assert.Contains("signed in to Digisensus", world.Log.Lines);

        var register = world.Network.Requests.Single(request => request.Url.AbsolutePath == "/v1/auth/register");
        var body = Assert.NotNull(register.Json);
        Assert.Equal(["user@example.com", "2026-11-23", "Test PC", "FRIEND1", "r1"],
            new[] { "email", "tos_version", "device_name", "referral_code", "referral_terms_version" }.Select(key => body.Str(key)));
        Assert.True(register.Header("Content-Type") == "application/json" && register.Header("Authorization") is null);
        Assert.Equal(world.AppVersion.DeviceID, register.Header("X-Device-ID"));
        var poll = world.Network.Requests.First(request => request.Url.AbsolutePath.EndsWith("/poll"));
        Assert.True(poll.Method == HttpMethod.Post && poll.Header("Authorization") == "Bearer sec");
        Assert.Equal("Bearer drk_new", world.Network.Requests[^1].Header("Authorization"));
    }

    [Fact]
    public async Task ARefusedOrExpiredSignInExplainsItself()
    {
        var account = world.Account();
        world.Network.Enqueue(200, Config);
        world.Network.Enqueue(429, """{"error":{"code":"rate_limited","message":"Too many emails. Try again in an hour."}}""");
        await account.RegisterAsync("user@example.com");
        Assert.Equal(new AccountState.SignedOut(), account.State);
        Assert.Equal("Too many emails. Try again in an hour.", account.Message);
        Assert.Null(Assert.NotNull(world.Network.Requests[^1].Json).Member("referral_code"));

        world.Network.Enqueue(200, Config);
        world.Network.Enqueue(500, "oops");
        await account.RegisterAsync("user@example.com");
        Assert.Equal("Couldn't start signing in (500).", account.Message);

        world.Network.Enqueue(200, "{}");
        await account.RegisterAsync("user@example.com");
        Assert.Equal("The Digisensus service sent an unexpected answer.", account.Message);

        world.Network.Enqueue(200, Config);
        world.Network.Enqueue(201, """{"registration_id":"reg1","poll_secret":"sec","expires_at":"2001-01-01T00:00:00Z"}""");
        await account.RegisterAsync("user@example.com");
        Assert.Equal("The confirmation link expired. Send a new one.", account.Message);

        world.Network.Enqueue(200, Config);
        world.Network.Enqueue(201, """{"registration_id":"reg1","poll_secret":"sec"}""");
        world.Network.Enqueue(410, """{"error":{"message":"This sign-in request has expired."}}""");
        await account.RegisterAsync("user@example.com");
        Assert.Equal("This sign-in request has expired.", account.Message);
        Assert.Equal(2, world.Time.Waits[^1].TotalSeconds);
        Assert.Null(world.Secrets.Get(account.TokenAccount));
    }

    [Fact]
    public async Task CancellingStopsWaitingWithoutAMessage()
    {
        var account = world.Account();
        var polled = 0;
        world.Network.Route(request =>
        {
            if (request.Url.AbsolutePath == "/v1/auth/config") return new Answer(200, Config);
            if (request.Url.AbsolutePath == "/v1/auth/register") return new Answer(201, """{"registration_id":"reg1","poll_secret":"sec","expires_at":"2099-01-01T00:00:00Z"}""");
            if (++polled == 3) account.Cancel();
            return new Answer(202, "{}");
        });
        await account.RegisterAsync("user@example.com");
        Assert.Equal(new AccountState.SignedOut(), account.State);
        Assert.Null(account.Message);
        Assert.InRange(polled, 3, 4);
    }

    [Fact]
    public async Task ASavedTokenSignsInAtLaunchAndARevokedOneSignsOut()
    {
        var account = SignedIn();
        Assert.Equal(new AccountState.SignedIn("user@example.com"), account.State);
        Assert.Equal("drk_saved", account.DeviceToken);
        Assert.Null(account.SpendingBlock);

        var resets = world.Time.GetUtcNow().AddHours(3).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
        world.Network.Enqueue(200, $$"""{"email":"new@example.com","free_d":0,"daily_free_d":2,"tier":"","resets_at":"{{resets}}"}""");
        world.Network.Enqueue(200, Models);
        await account.RefreshAsync();
        Assert.Equal(new AccountState.SignedIn("new@example.com"), account.State);
        Assert.StartsWith("Today's free Digisensus credit is used up. It renews at ", account.SpendingBlock);

        world.Network.Enqueue(403, """{"error":{"message":"This device was signed out."}}""");
        await account.RefreshAsync();
        Assert.Equal(new AccountState.SignedOut(), account.State);
        Assert.Equal("This device was signed out.", account.Message);
        Assert.True(account.Balance is null && account.Models.Count == 0 && account.DeviceToken is null);
        Assert.True(world.Secrets.Get(account.TokenAccount) is null && world.Settings.GetString(DigisensusAccount.EmailKey) is null);

        world.Network.Forget();
        await account.RefreshAsync();
        Assert.Empty(world.Network.Requests);
    }

    [Fact]
    public async Task InviteLinksNeedTheCurrentReferralTerms()
    {
        var account = SignedIn();
        world.Network.Enqueue(200, Config);
        world.Network.Enqueue(400, """{"error":{"code":"referral_terms_outdated","message":"Outdated.","terms_version":"r2"}}""");
        world.Network.Enqueue(200, """{"agreed":true,"terms_version":"r2","terms_url":"ftp://nowhere","reward_d":5,"max_per_year":20,"code":"ABC123","link":"https://recorder.example/i/ABC123","referrals":[{"friend":"a***@example.com","status":"pending","created_at":"2026-11-01T10:00:00Z"},{"friend":"broken"}]}""");
        await account.AgreeToReferralTermsAsync();
        var referral = Assert.IsType<AccountReferral>(account.Referral);
        Assert.Equal(new AccountReferral(true, "r2", null, 5, 20, "ABC123", new Uri("https://recorder.example/i/ABC123"),
            [new ReferralFriend("a***@example.com", "pending", new DateTimeOffset(2026, 11, 1, 10, 0, 0, TimeSpan.Zero))]), referral);
        Assert.Equal(["r1", "r2"], world.Network.Requests.Skip(1).Select(request => Assert.NotNull(request.Json).Str("terms_version")));

        world.Network.Enqueue(200, """{"agreed":true,"terms_version":"r2","referrals":[]}""");
        await account.RefreshReferralAsync();
        Assert.True(account.Referral is { Code: null, Reward: 5, MaxPerYear: 20 } && account.Referral.Friends.Count == 0);

        world.Network.Enqueue(403, """{"error":{"message":"Referrals are closed."}}""");
        await account.AgreeToReferralTermsAsync();
        Assert.Equal("Referrals are closed.", account.Message);
        Assert.Equal("r2", Assert.NotNull(world.Network.Requests[^1].Json).Str("terms_version"));
    }

    [Fact]
    public async Task SigningOutAndDeletingTheAccountForgetTheDevice()
    {
        var account = SignedIn();
        world.Network.Enqueue(500, "{}");
        await account.DeleteAccountAsync();
        Assert.Equal("Couldn't delete the account (500).", account.Message);
        Assert.True(account.IsSignedIn);

        world.Network.Enqueue(204, "");
        await account.DeleteAccountAsync();
        Assert.Equal("Your Digisensus account was deleted.", account.Message);
        Assert.True(!account.IsSignedIn && world.Secrets.Get(account.TokenAccount) is null);
        Assert.Equal(HttpMethod.Delete, world.Network.Requests[^1].Method);

        var again = SignedIn();
        world.Network.Forget();
        world.Network.Enqueue(204, "");
        await again.SignOutAsync();
        var request = Assert.Single(world.Network.Requests);
        Assert.True(request.Url.AbsolutePath == "/v1/auth/token" && request.Header("Authorization") == "Bearer drk_saved");
        Assert.True(!again.IsSignedIn && world.Secrets.Get(again.TokenAccount) is null);
    }

    [Fact]
    public void TheTokenIsKeptPerServer()
    {
        Assert.Equal("digisensus-device-token", DigisensusAccount.TokenAccountFor(DigisensusAccount.PublicServer));
        Assert.Equal("digisensus-device-token.localhost-8080", DigisensusAccount.TokenAccountFor(new Uri("http://localhost:8080")));
        Assert.Equal("digisensus-device-token.staging.example-0", DigisensusAccount.TokenAccountFor(new Uri("https://staging.example/")));
        Assert.Equal(new Uri("https://recorder.example/tos"), world.Account().TermsURL);
        Assert.Equal(new Uri("https://recorder.example/privacy"), world.Account().PrivacyURL);
        Assert.Equal(new Uri("https://recorder.example/referral-terms"), world.Account().DefaultReferralTermsURL);
        Assert.EndsWith(" D", DigisensusAccount.Credit(5));
    }
}
