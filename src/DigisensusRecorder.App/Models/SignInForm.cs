using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public sealed class SignInForm : Observable
{
    public const string LastEmailKey = "digisensusLastEmail";

    private readonly ISettingsStore settings;
    private string email;
    private bool acceptedTerms;
    private string inviteCode = "";
    private bool acceptedReferralTerms;

    public SignInForm(ISettingsStore settings)
    {
        this.settings = settings;
        email = settings.GetString(LastEmailKey) ?? "";
    }

    public string Email
    {
        get => email;
        set
        {
            if (Set(ref email, value ?? "")) Changed(nameof(EmailLooksValid));
        }
    }

    public bool AcceptedTerms
    {
        get => acceptedTerms;
        set => Set(ref acceptedTerms, value);
    }

    public string InviteCode
    {
        get => inviteCode;
        set
        {
            if (Set(ref inviteCode, value ?? "")) Changed(nameof(HasInviteCode));
        }
    }

    public bool AcceptedReferralTerms
    {
        get => acceptedReferralTerms;
        set => Set(ref acceptedReferralTerms, value);
    }

    public bool HasInviteCode => InviteCode.Trim().Length > 0;

    public bool EmailLooksValid
    {
        get
        {
            var parts = Email.Trim().Split('@', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length == 2 && parts[1].Contains('.') && !parts[1].EndsWith('.');
        }
    }

    public void Send(DigisensusAccount account)
    {
        if (!EmailLooksValid || !AcceptedTerms) return;
        settings.Set(LastEmailKey, Email);
        _ = account.RegisterAsync(Email, InviteCode);
    }
}
