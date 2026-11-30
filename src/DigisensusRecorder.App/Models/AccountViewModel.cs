using System.Globalization;
using System.Windows.Input;
using System.Windows.Threading;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public sealed record ReferralLotRow(double Remaining, string Expires);

public sealed record ReferralFriendRow(string Masked, string Status, bool IsApproved, bool IsRefused);

public sealed class AccountViewModel : Observable, IDisposable
{
    private readonly DigisensusAccount account;
    private readonly ILinkOpener links;
    private readonly Dispatcher dispatcher;
    private bool wasSignedIn;

    public AccountViewModel(DigisensusAccount account, ISettingsStore settings, ILinkOpener links, Dispatcher dispatcher)
    {
        this.account = account;
        this.links = links;
        this.dispatcher = dispatcher;
        Form = new SignInForm(settings);
        Form.PropertyChanged += (_, _) => ChangedAll(nameof(CanSend), nameof(TermsAcceptance), nameof(HasInviteCode), nameof(CanGetInviteLink));
        wasSignedIn = account.IsSignedIn;
        Send = new Command(() => Form.Send(account));
        Resend = new Command(() =>
        {
            if (account.State is AccountState.Waiting waiting) _ = account.ResendAsync(waiting.Email);
        });
        Cancel = new Command(account.Cancel);
        Refresh = new Command(() => _ = account.RefreshAsync());
        SignOut = new Command(() => _ = account.SignOutAsync());
        AgreeToReferralTerms = new Command(() => _ = account.AgreeToReferralTermsAsync());
        CopyLink = new Command(() => Pasteboard.Copy(Referral?.Link?.AbsoluteUri ?? Referral?.Code ?? ""));
        OpenTerms = new Command(() => links.Open(account.TermsURL.AbsoluteUri));
        OpenPrivacy = new Command(() => links.Open(account.PrivacyURL.AbsoluteUri));
        OpenReferralTerms = new Command(() => links.Open((account.ReferralTermsURL ?? account.DefaultReferralTermsURL).AbsoluteUri));
        OpenInviteTerms = new Command(() => links.Open(InviteTermsURL.AbsoluteUri));
        account.Changed += ShowLater;
    }

    public SignInForm Form { get; }

    public ICommand Send { get; }

    public ICommand Resend { get; }

    public ICommand Cancel { get; }

    public ICommand Refresh { get; }

    public ICommand SignOut { get; }

    public ICommand AgreeToReferralTerms { get; }

    public ICommand CopyLink { get; }

    public ICommand OpenTerms { get; }

    public ICommand OpenPrivacy { get; }

    public ICommand OpenReferralTerms { get; }

    public ICommand OpenInviteTerms { get; }

    public bool IsSigningIn => account.State is AccountState.SignedOut or AccountState.Sending;

    public bool IsSending => account.State is AccountState.Sending;

    public bool IsWaiting => account.State is AccountState.Waiting;

    public bool IsSignedIn => account.State is AccountState.SignedIn;

    public string Address => account.State switch
    {
        AccountState.SignedIn signedIn => signedIn.Email,
        AccountState.Waiting waiting => waiting.Email,
        _ => "",
    };

    public string Initial => Address.Length == 0 ? "" : StringInfo.GetNextTextElement(Address).ToUpper(CultureInfo.CurrentCulture);

    public string WaitingTitle => L.T("Check your inbox at {0}", Address);

    public string WaitingDetail => account.State is AccountState.Waiting waiting
        ? L.T("Open the link in the email and confirm your email address, on any device. The app signs in by itself. The link works until {0}.",
            DateText.ShortTime(waiting.Expires))
        : "";

    public string SignedInTitle => L.T("Signed in as {0}", Address);

    public string TermsAcceptance => Form.HasInviteCode
        ? L.T("I accept the Terms of Service and the Referral Program Terms")
        : L.T("I accept the Terms of Service");

    public bool HasInviteCode => Form.HasInviteCode;

    public string TermsLink => account.TermsURL.AbsoluteUri;

    public string ReferralTermsLink => (account.ReferralTermsURL ?? account.DefaultReferralTermsURL).AbsoluteUri;

    public void OpenLink(string link) => links.Open(link);

    public bool CanSend => Form.EmailLooksValid && Form.AcceptedTerms && !IsSending;

    public string? Message => account.Message;

    public bool HasBalance => account.Balance is not null;

    public double Free => account.Balance?.Free ?? 0;

    public double DailyFree => account.Balance?.DailyFree ?? 0;

    public double FreeFraction => DailyFree > 0 ? Math.Clamp(Free / DailyFree, 0, 1) : 0;

    public string Renews => account.Balance?.ResetsAt is { } resets ? L.T("· renews at {0}", DateText.ShortTime(resets)) : "";

    public IReadOnlyList<ReferralLotRow> ReferralLots =>
        [.. (account.Balance?.ReferralLots ?? []).Select(lot => new ReferralLotRow(lot.Remaining, L.T("· expires {0}", ShortDate(lot.ExpiresAt))))];

    public bool CreditIsUsedUp => account.Balance is { CanSpend: false };

    public bool HasInviteLink => Referral is { Agreed: true, Code: not null };

    public string InviteCode => Referral?.Code ?? "";

    public string InviteLink => Referral?.Link?.AbsoluteUri ?? "";

    public bool HasLinkToShare => InviteLink.Length > 0;

    public bool HasNoFriends => Referral is { Friends.Count: 0 };

    public IReadOnlyList<ReferralFriendRow> Friends =>
        [.. (Referral?.Friends ?? []).Select(friend => new ReferralFriendRow(
            friend.Masked, StatusText(friend.Status), friend.Status == "approved", friend.Status is "rejected" or "revoked"))];

    public double Reward => Referral?.Reward ?? account.ReferralReward;

    public string InviteRules =>
        L.T("Credited after your friend's first transcription of a minute or more. Up to {0} friends a year.", Referral?.MaxPerYear ?? 0);

    public bool CanGetInviteLink => Form.AcceptedReferralTerms;

    public static string StatusText(string status) => status switch
    {
        "pending_activity" => L.T("Waiting for first transcription"),
        "approved" => L.T("Credit added"),
        "held" => L.T("Being reviewed"),
        "rejected" => L.T("Not eligible"),
        "expired" => L.T("Expired"),
        "revoked" => L.T("Credit removed"),
        _ => status,
    };

    public void RefreshReferral()
    {
        if (account.IsSignedIn) _ = account.RefreshReferralAsync();
    }

    public void DeleteAccount() => _ = account.DeleteAccountAsync();

    public void Dispose() => account.Changed -= ShowLater;

    private AccountReferral? Referral => account.Referral;

    private Uri InviteTermsURL => Referral?.TermsURL ?? account.ReferralTermsURL ?? account.DefaultReferralTermsURL;

    private static string ShortDate(DateTimeOffset instant) =>
        LocalCalendar.Current.WallClock(instant).ToString("d MMM yyyy", CultureInfo.CurrentCulture);

    private void ShowLater() => dispatcher.BeginInvoke(Show);

    private void Show()
    {
        var signedIn = account.IsSignedIn;
        if (signedIn && !wasSignedIn) RefreshReferral();
        wasSignedIn = signedIn;
        Changed("");
    }
}
