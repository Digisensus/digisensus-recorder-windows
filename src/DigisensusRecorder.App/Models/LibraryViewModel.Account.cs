using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public sealed partial class LibraryViewModel
{
    public string BadgeLetter { get; private set; } = "";

    public bool BadgeIsLetter => BadgeLetter.Length > 0;

    public bool BadgeIsServer => !BadgeIsLetter && library.AI.Service == AIService.Own;

    public bool BadgeIsSparkle => !BadgeIsLetter && !BadgeIsServer;

    public string AccountTitle { get; private set; } = "";

    public string AccountDetail { get; private set; } = "";

    public bool AccountDetailIsLink { get; private set; }

    public bool AccountWraps { get; private set; }

    public string AccountHelp { get; private set; } = "";

    public bool ShowsCreditBar { get; private set; }

    public double CreditFraction { get; private set; }

    public string? CreditHelp { get; private set; }

    public bool TranscriptsAreOff => library.AI.Service == AIService.Off;

    public static string CreditHelpFor(AccountBalance balance)
    {
        var free = DigisensusAccount.Credit(balance.Free);
        var daily = DigisensusAccount.Credit(balance.DailyFree);
        if (balance.Referral <= 0) return L.T("{0} of {1} free credit left today", free, daily);
        return L.T("{0} of {1} free credit left today, plus {2} referral credit", free, daily, DigisensusAccount.Credit(balance.Referral));
    }

    public void OpenAccount()
    {
        if (library.TrialStatus is { OpensPrompt: true }) library.TrialPrompt = new TrialPrompt();
        else OpenSettings(SettingsTab.AI);
    }

    private void RebuildAccount()
    {
        var account = library.Account;
        var service = library.AI.Service;
        var trial = library.TrialStatus;
        AccountHelp = trial?.Detail ?? L.T("Transcription & AI settings");
        AccountWraps = trial is not null;
        BadgeLetter = service == AIService.Digisensus && account.State is AccountState.SignedIn signedIn && signedIn.Email.Length > 0
            ? signedIn.Email[..1].ToUpperInvariant() : "";
        ShowsCreditBar = false;
        AccountDetailIsLink = false;
        CreditHelp = null;
        switch (service)
        {
            case var _ when trial is not null:
                AccountTitle = trial.Title;
                AccountDetail = trial.Detail;
                AccountDetailIsLink = true;
                break;
            case AIService.Digisensus when account.IsSignedIn && account.Balance is { } balance:
                AccountTitle = L.T("Free credit today");
                AccountDetail = "";
                ShowsCreditBar = true;
                CreditFraction = balance.DailyFree > 0 ? Math.Clamp(balance.Free / balance.DailyFree, 0, 1) : 0;
                CreditHelp = CreditHelpFor(balance);
                break;
            case AIService.Digisensus when account.IsSignedIn:
                AccountTitle = "Digisensus";
                AccountDetail = L.T("Signed in");
                break;
            case AIService.Digisensus:
                AccountTitle = L.T("Not signed in");
                AccountDetail = L.T("Sign in for transcripts");
                AccountDetailIsLink = true;
                break;
            case AIService.Own:
                AccountTitle = AIService.Own.Label();
                var server = library.AI.Transcription.Server;
                AccountDetail = Uri.TryCreate(server, UriKind.Absolute, out var address) && address.Host.Length > 0 ? address.Host : server;
                break;
            default:
                AccountTitle = L.T("Transcripts off");
                AccountDetail = L.T("Set up");
                AccountDetailIsLink = true;
                break;
        }
        ChangedAll(nameof(BadgeLetter), nameof(BadgeIsServer), nameof(BadgeIsSparkle), nameof(BadgeIsLetter), nameof(AccountTitle), nameof(AccountDetail),
            nameof(AccountDetailIsLink), nameof(AccountWraps), nameof(AccountHelp), nameof(ShowsCreditBar), nameof(CreditFraction), nameof(CreditHelp),
            nameof(TranscriptsAreOff));
    }
}
