using System.Text.Json;

namespace DigisensusRecorder.Core.Tests;

public class TrialTests : IDisposable
{
    private const string Config = """{"tos_version":"2026-11-23","trial":{"available":true,"calls":3,"audio_seconds":10800}}""";
    private const string Fresh = """{"calls":3,"calls_used":0,"audio_seconds":10800,"audio_seconds_used":0,"ended":false}""";
    private const string Started = $$$"""{"api_token":"drk_trial","trial":{{{Fresh}}}}""";
    private const string Models = """{"data":[{"id":"whisper-100","kind":"transcription"},{"id":"chat-100","kind":"chat"}]}""";

    private readonly World world = new();

    public void Dispose() => world.Dispose();

    private static string AccountWith(string trial) => $$$"""{"email":"","tier":"","trial":{{{trial}}}}""";

    private static string Refusal(string code, string message) => $$$"""{"error":{"code":"{{{code}}}","message":"{{{message}}}"}}""";

    private static JsonElement Json(string text) => Assert.NotNull(JsonRead.Object(text));

    private void Answer(params (int Status, string Body)[] answers)
    {
        world.Network.Forget();
        foreach (var (status, body) in answers) world.Network.Enqueue(status, body);
    }

    private void ForgetSettings()
    {
        foreach (var key in new[] { DigisensusAccount.TrialKey, DigisensusAccount.TrialCallChosenKey, DigisensusAccount.TrialClosedKey, DigisensusAccount.EmailKey })
        {
            world.Settings.Remove(key);
        }
    }

    private async Task<DigisensusAccount> StartedAccount()
    {
        var account = world.Account();
        Answer((200, Config), (201, Started), (200, AccountWith(Fresh)), (200, Models));
        Assert.Equal(new TrialStart.Started(), await account.StartTrialAsync());
        return account;
    }

    private async Task<string> Failure(Func<Task> work)
    {
        try
        {
            await work();
            return "none";
        }
        catch (TranscriptionError error)
        {
            return error.Reason == TranscriptionError.Kind.TrialEnded ? "trial ended" : $"refused {error.Status}";
        }
        catch (SummaryError error)
        {
            return error.Reason == SummaryError.Kind.TrialEnded ? "trial ended" : $"refused {error.Status}";
        }
    }

    [Fact]
    public void TrialIsReadFromTheAccountAndTheStartReply()
    {
        var used = Assert.IsType<AccountTrial>(AccountTrial.From(Json(
            """{"calls":3,"calls_used":2,"audio_seconds":10800,"audio_seconds_used":1234.5,"ended":false}""")));
        Assert.Equal(new AccountTrial(3, 10800) { CallsUsed = 2, AudioSecondsUsed = 1234.5, Ended = false }, used);
        Assert.True(used.CallsLeft == 1 && !used.HasEnded);

        var fresh = Assert.IsType<AccountTrial>(AccountTrial.From(Json(Started).Member("trial")));
        Assert.True(fresh.CallsLeft == 3 && fresh.AudioSeconds == 10800 && !fresh.HasEnded);
        Assert.Equal(fresh, AccountTrial.From(Json(JsonText.Compact(fresh.Json))));

        Assert.Null(AccountTrial.From(null));
        Assert.Null(AccountTrial.From(Json("""{"email":"someone@example.com"}""")));
        Assert.Null(AccountTrial.From(Json("""{"calls":"3","audio_seconds":10800}""")));
    }

    [Fact]
    public void TrialEndsByTheFlagTheCallsOrTheAudio()
    {
        var flagged = new AccountTrial(3, 10800) { CallsUsed = 1, AudioSecondsUsed = 60, Ended = true };
        Assert.True(flagged.HasEnded && flagged.CallsLeft == 0);
        Assert.True(new AccountTrial(3, 10800) { CallsUsed = 3 }.HasEnded);
        Assert.True(new AccountTrial(3, 10800) { CallsUsed = 1, AudioSecondsUsed = 10800 }.HasEnded);
        Assert.False(new AccountTrial(3, 10800) { CallsUsed = 2, AudioSecondsUsed = 10799 }.HasEnded);
    }

    [Fact]
    public async Task OfferComesFromTheServiceAndOnlyWithoutAnAccountOrATrial()
    {
        var account = world.Account();
        Assert.False(account.OffersTrial);
        Answer((200, Config));
        await account.LoadTrialOfferAsync();
        Assert.True(account.OffersTrial && account.TrialIsOffered && account.Trial is null && account.DeviceToken is null);
        var asked = Assert.Single(world.Network.Requests);
        Assert.Equal("/v1/auth/config", asked.Url.AbsolutePath);
        Assert.Null(asked.Header("X-Device-ID"));
        Assert.Equal(world.AppVersion.Build, asked.Header("X-App-Build"));

        await account.LoadTrialOfferAsync();
        Assert.Single(world.Network.Requests);

        var elsewhere = world.Account(secrets: new InMemorySecretStore());
        Answer((200, """{"tos_version":"2026-11-23","trial":{"available":false,"calls":3,"audio_seconds":10800}}"""));
        await elsewhere.LoadTrialOfferAsync();
        Assert.False(elsewhere.OffersTrial);

        var offline = world.Account(secrets: new InMemorySecretStore());
        Answer((503, "busy"), (200, Config));
        await offline.LoadTrialOfferAsync();
        Assert.False(offline.OffersTrial);
        await offline.CheckTrialAsync();
        Assert.True(offline.OffersTrial);
    }

    [Fact]
    public async Task StartingTheTrialKeepsItsTokenAndWorksLikeAnAccountForRequests()
    {
        var account = await StartedAccount();

        var sent = world.Network.Requests;
        Assert.Equal(["/v1/auth/config", "/v1/trial", "/v1/account", "/v1/models"], sent.Select(request => request.Url.AbsolutePath));
        Assert.Equal(HttpMethod.Post, sent[1].Method);
        var body = Assert.NotNull(sent[1].Json);
        Assert.Equal("2026-11-23", body.Str("tos_version"));
        Assert.Equal("Test PC", body.Str("device_name"));
        Assert.True(sent[1].Header("X-Device-ID") == world.AppVersion.DeviceID && world.AppVersion.DeviceID is not null);
        Assert.Null(sent[1].Header("Authorization"));
        Assert.Equal("Bearer drk_trial", sent[2].Header("Authorization"));

        Assert.True(account.TrialIsRunning && !account.TrialHasEnded && !account.IsSignedIn);
        Assert.Equal(new AccountState.SignedOut(), account.State);
        Assert.Equal(3, account.TrialCallsLeft);
        Assert.True(account.DeviceToken == "drk_trial" && world.Secrets.Get(account.TokenAccount) == "drk_trial");
        Assert.Equal("whisper-100", account.Model("transcription", fallback: "none"));
        Assert.False(account.OffersTrial);
        Assert.Null(account.Balance);
        Assert.Contains("started the free calls", world.Log.Lines);

        var relaunched = world.Account();
        Assert.True(relaunched.TrialIsRunning && relaunched.DeviceToken == "drk_trial" && relaunched.TrialCallsLeft == 3);
        Answer((200, AccountWith(Fresh)), (200, Models));
        await relaunched.CheckTrialAsync();
        Assert.Equal(["/v1/account", "/v1/models"], world.Network.Requests.Select(request => request.Url.AbsolutePath));
    }

    [Fact]
    public async Task FirstTrialCallWaitsForAClickAndTheRestFollowTheAutomaticSetting()
    {
        var account = await StartedAccount();
        Assert.False(account.TranscribesNewCallsByItself);
        account.NoteTrialCallChosen();
        Assert.True(account.TranscribesNewCallsByItself);
        Assert.True(world.Account().TranscribesNewCallsByItself);
        account.EndTrial();
        Assert.False(account.TranscribesNewCallsByItself);
    }

    [Fact]
    public async Task CallsLeftFollowTheAccountAndTheTrialEndsWithTheLastOne()
    {
        var account = await StartedAccount();

        Answer((200, AccountWith("""{"calls":3,"calls_used":2,"audio_seconds":10800,"audio_seconds_used":900,"ended":false}""")), (200, Models));
        await account.RefreshAsync();
        Assert.True(account.TrialCallsLeft == 1 && account.TrialIsRunning);

        Answer((200, AccountWith("""{"calls":3,"calls_used":3,"audio_seconds":10800,"audio_seconds_used":1500,"ended":true}""")), (200, Models));
        await account.RefreshAsync();
        Assert.True(account.TrialHasEnded && !account.TrialIsRunning && account.TrialCallsLeft == 0);
        Assert.True(world.Account().TrialHasEnded);
    }

    [Fact]
    public async Task RefusedPaymentForATrialEndsItAndStaysEnded()
    {
        var account = await StartedAccount();
        account.EndTrial();
        Assert.True(account.TrialHasEnded && account.TrialCallsLeft == 0);
        Assert.Contains("the free calls are used up", world.Log.Lines);

        Answer((200, AccountWith(Fresh)), (200, Models));
        await account.RefreshAsync();
        Assert.True(account.TrialHasEnded);
        Assert.True(world.Account().TrialHasEnded);
    }

    [Fact]
    public async Task TrialEndedAnswersAreToldApartFromOtherRefusals()
    {
        var ended = Refusal("trial_ended", "The free calls on this computer are used up.");
        var transcription = new TranscriptionSettings { Server = "https://recorder.example", ApiKey = "drk_trial" };
        var summary = new SummarySettings { Server = "https://recorder.example", ApiKey = "drk_trial" };
        TranscriptSegment[] turns = [new() { Id = null, RecordingId = 1, Channel = TranscriptChannel.Me, StartTime = 0, EndTime = 2, Text = "Labas" }];
        var file = Path.Combine(Path.GetTempPath(), $"trial-{Guid.NewGuid()}.ogg");
        File.WriteAllText(file, "OggS");
        try
        {
            Answer((402, ended));
            Assert.Equal("trial ended", await Failure(() => world.TranscriptionClient(transcription).PollAsync("j1")));
            Answer((402, ended));
            Assert.Equal("trial ended", await Failure(() => world.TranscriptionClient(transcription).SubmitAsync(file)));
            Answer((402, ended));
            Assert.Equal("trial ended", await Failure(() => world.SummaryClient(summary).SummarizeAsync(turns)));
            Answer((402, ended));
            var error = await Assert.ThrowsAsync<TranscriptionError>(() => world.TranscriptionClient(transcription).PollAsync("j1"));
            Assert.Equal("The free calls on this computer are used up.", error.Message);

            Answer((402, Refusal("insufficient_credits", "Today's free Digisensus credit is used up.")));
            Assert.Equal("refused 402", await Failure(() => world.TranscriptionClient(transcription).PollAsync("j1")));
            Answer((402, ended));
            Assert.Equal("refused 402",
                await Failure(() => world.TranscriptionClient(transcription with { Provider = AIProvider.Custom }).PollAsync("j1")));
            Answer((403, ended));
            Assert.Equal("refused 403", await Failure(() => world.SummaryClient(summary).SummarizeAsync(turns)));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task SigningInReplacesTheTrialWithTheAccount()
    {
        var account = await StartedAccount();
        account.NoteTrialCallChosen();

        Answer(
            (200, Config),
            (201, """{"registration_id":"r1","poll_secret":"s1","poll_interval":1}"""),
            (200, """{"api_token":"drk_account","email":"someone@example.com"}"""),
            (200, """{"email":"someone@example.com","tier":"free","free_d":3,"daily_free_d":3}"""),
            (200, """{"data":[{"id":"whisper-account","kind":"transcription"}]}"""));
        await account.RegisterAsync("someone@example.com");

        Assert.Equal(new AccountState.SignedIn("someone@example.com"), account.State);
        Assert.True(account.Trial is null && !account.TrialIsRunning && !account.TrialHasEnded && account.TrialCallsLeft == 0);
        Assert.True(account.DeviceToken == "drk_account" && world.Secrets.Get(account.TokenAccount) == "drk_account");
        Assert.True(account.TranscribesNewCallsByItself);
        Assert.Equal(3, account.Balance?.DailyFree);
        Assert.Equal("whisper-account", account.Model("transcription", fallback: ""));
        Assert.Null(world.Settings.Get(DigisensusAccount.TrialKey));
        Assert.Null(world.Settings.Get(DigisensusAccount.TrialCallChosenKey));
        Assert.Equal("someone@example.com", world.Settings.GetString(DigisensusAccount.EmailKey));

        Answer((204, ""));
        await account.SignOutAsync();
        Assert.Equal([HttpMethod.Delete], world.Network.Requests.Select(request => request.Method));
        await account.LoadTrialOfferAsync();
        Assert.True(!account.OffersTrial && !account.IsSignedIn && account.DeviceToken is null);
        Assert.Single(world.Network.Requests);
    }

    [Fact]
    public async Task SigningOutLeavesATrialAlone()
    {
        var account = await StartedAccount();
        Answer();
        await account.SignOutAsync();
        await account.DeleteAccountAsync();
        await account.RefreshReferralAsync();
        await account.AgreeToReferralTermsAsync();
        Assert.True(account.TrialIsRunning && account.DeviceToken == "drk_trial" && world.Secrets.Get(account.TokenAccount) == "drk_trial");
        Assert.False(account.InvitesAreOpen);
        Assert.Empty(world.Network.Requests);
    }

    [Fact]
    public async Task OutdatedTermsAreFetchedAgainOnce()
    {
        var account = world.Account();
        Answer(
            (200, Config), (409, Refusal("tos_outdated", "The Terms of Service have changed.")),
            (200, """{"tos_version":"2026-12-01","trial":{"available":true,"calls":3,"audio_seconds":10800}}"""),
            (201, Started), (200, AccountWith(Fresh)), (200, Models));
        Assert.Equal(new TrialStart.Started(), await account.StartTrialAsync());
        var posts = world.Network.Requests.Where(request => request.Url.AbsolutePath == "/v1/trial");
        Assert.Equal(["2026-11-23", "2026-12-01"], posts.Select(request => Assert.NotNull(request.Json).Str("tos_version")));

        ForgetSettings();
        var stuck = world.Account(secrets: new InMemorySecretStore());
        Answer(
            (200, Config), (409, Refusal("tos_outdated", "Changed.")),
            (200, Config), (409, Refusal("tos_outdated", "Changed again.")));
        Assert.Equal(new TrialStart.Failed("Changed again."), await stuck.StartTrialAsync());
        Assert.Equal(4, world.Network.Requests.Count);
    }

    [Fact]
    public async Task RefusalsShowTheServersWordsAndLeadToSigningIn()
    {
        var used = world.Account();
        Answer((200, Config), (403, Refusal("trial_used", "The free calls on this computer are used up.")));
        Assert.Equal(new TrialStart.Refused("The free calls on this computer are used up."), await used.StartTrialAsync());
        Assert.True(used.TrialHasEnded && used.DeviceToken is null && !used.OffersTrial);
        Assert.True(world.Account().TrialHasEnded);
        ForgetSettings();

        var unavailable = world.Account();
        Answer((200, Config), (403, Refusal("trial_unavailable", "Not available right now.")));
        Assert.Equal(new TrialStart.Refused("Not available right now."), await unavailable.StartTrialAsync());
        Assert.True(!unavailable.OffersTrial && unavailable.Trial is null);

        var throttled = world.Account();
        Answer((200, Config), (429, Refusal("too_many_requests", "Too many free trials were started from here.")));
        Assert.Equal(new TrialStart.Refused("Too many free trials were started from here."), await throttled.StartTrialAsync());
        Assert.True(throttled.OffersTrial);

        var nameless = world.Account();
        Answer((200, Config), (400, Refusal("device_required", "This computer could not be identified.")));
        Assert.Equal(new TrialStart.Refused("This computer could not be identified."), await nameless.StartTrialAsync());
        Assert.True(nameless.OffersTrial);

        var broken = world.Account();
        Answer((200, Config), (500, Refusal("internal_error", "Something went wrong. Please try again.")));
        Assert.Equal(new TrialStart.Failed("Something went wrong. Please try again."), await broken.StartTrialAsync());
        Assert.True(broken.OffersTrial);

        var puzzled = world.Account();
        Answer((200, Config), (502, "bad gateway"));
        Assert.Equal(new TrialStart.Failed("The Digisensus service sent an unexpected answer."), await puzzled.StartTrialAsync());
        Answer((200, "{}"));
        Assert.Equal(new TrialStart.Failed("The Digisensus service sent an unexpected answer."), await puzzled.StartTrialAsync());

        var known = world.Account();
        Answer((200, Config), (403, Refusal("has_account", "This computer already has a Digisensus account.")));
        Assert.Equal(new TrialStart.Refused("This computer already has a Digisensus account."), await known.StartTrialAsync());
        Assert.True(!known.OffersTrial && known.Trial is null);
        var later = world.Account();
        Answer((200, Config));
        await later.LoadTrialOfferAsync();
        Assert.True(!later.OffersTrial);
        Assert.Empty(world.Network.Requests);
    }

    [Fact]
    public async Task TrialWhoseTokenStopsWorkingHasEnded()
    {
        var account = await StartedAccount();
        Answer((401, Refusal("unauthorized", "Sign in again.")));
        await account.RefreshAsync();
        Assert.True(account.TrialHasEnded && account.DeviceToken is null && world.Secrets.Get(account.TokenAccount) is null);
        Assert.True(account.State is AccountState.SignedOut && account.Message is null && account.Models.Count == 0);
        Assert.True(world.Account().TrialHasEnded);
    }

    [Fact]
    public async Task RunningTrialWithoutItsTokenIsOfferedAgain()
    {
        await StartedAccount();
        var elsewhere = world.Account(secrets: new InMemorySecretStore());
        Assert.True(elsewhere.Trial is null && elsewhere.DeviceToken is null);
        Answer((200, Config));
        await elsewhere.LoadTrialOfferAsync();
        Assert.True(elsewhere.OffersTrial);
    }

    [Fact]
    public void ASavedAccountClosesTheTrialForGood()
    {
        var account = world.Account();
        world.Secrets.Set(account.TokenAccount, "drk_saved");
        world.Settings.Set(DigisensusAccount.EmailKey, "user@example.com");
        world.Settings.Set(DigisensusAccount.TrialKey, new AccountTrial(3, 10800) { CallsUsed = 1 }.Json);
        var signedIn = world.Account();
        Assert.True(signedIn.IsSignedIn && signedIn.Trial is null && !signedIn.TrialIsRunning && signedIn.TrialCallsLeft == 0);
        Assert.True(world.Settings.GetBool(DigisensusAccount.TrialClosedKey));
        Assert.True(signedIn.TranscribesNewCallsByItself);
    }
}

public class TrialOfferTests
{
    private readonly InMemorySettingsStore settings = new();

    private bool Due(bool offered = true, int callsWaiting = 1, bool isRecording = false, bool isOnboarding = false) =>
        TrialOffer.IsDue(offered, callsWaiting, isRecording, isOnboarding, settings);

    [Fact]
    public void OfferIsDueOnceThereIsACallWithoutATranscript()
    {
        Assert.True(Due());
        Assert.True(Due(callsWaiting: 40));
        Assert.False(Due(offered: false));
        Assert.False(Due(callsWaiting: 0));
        Assert.False(Due(isRecording: true));
        Assert.False(Due(isOnboarding: true));
    }

    [Fact]
    public void NotNowStopsTheAutomaticOfferForGood()
    {
        TrialOffer.MarkDismissed(afterTheEnd: false, settings);
        Assert.False(TrialOffer.IsDue(offered: true, callsWaiting: 5, isRecording: false, isOnboarding: false, settings));
        Assert.True(TrialOffer.EndIsDue(ended: true, isRecording: false, isOnboarding: false, settings));
        Assert.True(settings.GetBool("trialOfferDismissed"));
    }

    [Fact]
    public void EndOfTheTrialIsAnnouncedOnce()
    {
        Assert.False(TrialOffer.EndIsDue(ended: false, isRecording: false, isOnboarding: false, settings));
        Assert.False(TrialOffer.EndIsDue(ended: true, isRecording: true, isOnboarding: false, settings));
        Assert.False(TrialOffer.EndIsDue(ended: true, isRecording: false, isOnboarding: true, settings));
        Assert.True(TrialOffer.EndIsDue(ended: true, isRecording: false, isOnboarding: false, settings));
        TrialOffer.MarkDismissed(afterTheEnd: true, settings);
        Assert.False(TrialOffer.EndIsDue(ended: true, isRecording: false, isOnboarding: false, settings));
        Assert.True(TrialOffer.IsDue(offered: true, callsWaiting: 1, isRecording: false, isOnboarding: false, settings));
        Assert.True(settings.GetBool("trialEndDismissed"));
    }

    [Fact]
    public void InviteIsSuggestedOnceToASignedInAccountWhileInvitesAreOpen()
    {
        Assert.True(InvitePrompt.IsDue(signedIn: true, settings));
        Assert.False(InvitePrompt.IsDue(signedIn: false, settings));
        Assert.False(InvitePrompt.IsDue(signedIn: true, settings, invitesAreOpen: false));
        InvitePrompt.MarkShown(settings);
        Assert.False(InvitePrompt.IsDue(signedIn: true, settings));
        Assert.True(settings.GetBool("invitePromptShown"));
    }
}

public class TrialStatusTests
{
    private static readonly AccountTrial Running = new(3, 10800) { CallsUsed = 1 };
    private static readonly AccountTrial Used = new(3, 10800) { CallsUsed = 3, Ended = true };

    private static TrialStatus? Status(
        AIService service = AIService.Digisensus, bool signedIn = false, AccountTrial? trial = null, bool offered = false, int callsWaiting = 0) =>
        TrialStatus.For(service, signedIn, trial, offered, callsWaiting);

    [Fact]
    public void FooterOffersTheTrialAndCountsTheCallsWaiting()
    {
        var none = Assert.IsType<TrialStatus.Offer>(Status(offered: true));
        Assert.Equal(new TrialStatus.Offer(0), none);
        Assert.Equal("Transcripts and summaries, free", none.Title);
        Assert.Equal("Try 3 calls free", none.Detail);
        Assert.True(none.OpensPrompt && none.IsOffer);

        Assert.Equal("5 calls waiting for a transcript", Status(offered: true, callsWaiting: 5)?.Title);
        Assert.Equal("1 call waiting for a transcript", Status(offered: true, callsWaiting: 1)?.Title);
        Assert.Equal(new TrialStatus.Offer(1), Status(AIService.Off, offered: true, callsWaiting: 1));
    }

    [Fact]
    public void FooterCountsTheTrialDownAndThenAsksToSignIn()
    {
        var left = Assert.IsType<TrialStatus.Running>(Status(trial: Running));
        Assert.Equal(new TrialStatus.Running(2, 3), left);
        Assert.Equal("Free trial", left.Title);
        Assert.Equal("2 of 3 calls left · Sign in to keep it free", left.Detail);
        Assert.True(!left.OpensPrompt && !left.IsOffer);

        var ended = Assert.IsType<TrialStatus.Ended>(Status(trial: Used));
        Assert.Equal("Free calls used", ended.Title);
        Assert.Equal("Sign in: 3 hours a day, free", ended.Detail);
        Assert.True(ended.OpensPrompt && !ended.IsOffer);
        Assert.Equal(new TrialStatus.Ended(), Status(AIService.Off, trial: Used));
    }

    [Fact]
    public void FooterStaysAsItWasWithAnAccountAnotherServiceOrNoOffer()
    {
        Assert.Null(Status(signedIn: true, trial: Running, offered: true));
        Assert.Null(Status(AIService.Own, offered: true, callsWaiting: 4));
        Assert.Null(Status(AIService.Own, trial: Used));
        Assert.Null(Status(AIService.Off, trial: Running));
        Assert.Null(Status(callsWaiting: 4));
    }

    private static string[] Forms(string code, string key)
    {
        using var stream = Assert.IsAssignableFrom<Stream>(typeof(Translations).Assembly.GetManifestResourceStream($"Strings.{code}.json"));
        using var document = JsonDocument.Parse(stream);
        var written = document.RootElement.GetProperty(key);
        return written.ValueKind == JsonValueKind.Object ? [.. written.EnumerateObject().Select(form => form.Name).Order(StringComparer.Ordinal)] : [""];
    }

    [Fact]
    public void CallsWaitingArePluralisedLikeCallsInEveryLanguage()
    {
        const string waiting = "{0} calls waiting for a transcript";
        const string calls = "{0} calls";
        Assert.Equal(["one", "other"], Forms("en", waiting));
        Assert.Equal(["few", "many", "one", "other"], Forms("lt", waiting));
        Assert.Equal("21 skambutis laukia stenogramos", Translations.For("lt").Format(waiting, [21]));
        Assert.Equal("3 skambučiai laukia stenogramos", Translations.For("lt").Format(waiting, [3]));
        Assert.Equal("10 skambučių laukia stenogramos", Translations.For("lt").Format(waiting, [10]));
        foreach (var code in AppLanguage.Codes)
        {
            Assert.Equal(Forms(code, calls), Forms(code, waiting));
            var forms = Assert.Contains(waiting, Translations.For(code).Entries);
            Assert.All(forms.Texts, text => Assert.Contains("{0}", text));
        }
    }
}
