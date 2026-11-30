using System.Windows.Threading;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public enum TrialPromptPage
{
    Pitch,
    Languages,
    SignIn,
}

public sealed class TrialPromptViewModel : Observable, IDisposable
{
    private readonly LibraryViewModel owner;
    private readonly LibraryStore library;
    private readonly DigisensusAccount account;
    private readonly ISettingsStore settings;
    private readonly ILinkOpener links;
    private readonly Dispatcher dispatcher;
    private IReadOnlyList<Languages.Choice>? allLanguages;
    private long? recordingID;
    private TrialPromptPage page = TrialPromptPage.Pitch;
    private bool isOpen;
    private bool isStarting;
    private bool canStart = true;
    private string? notice;
    private bool wasSignedIn;

    public TrialPromptViewModel(LibraryViewModel owner, ISettingsStore settings, ILinkOpener links, Dispatcher dispatcher)
    {
        this.owner = owner;
        this.settings = settings;
        this.links = links;
        this.dispatcher = dispatcher;
        library = owner.Library;
        account = library.Account;
        Account = new AccountViewModel(account, settings, links, dispatcher);
        wasSignedIn = account.IsSignedIn;
        account.Changed += ShowLater;
        library.AI.Changed += ShowLater;
    }

    public event Action? FocusWanted;

    public AccountViewModel Account { get; }

    public TrialPromptPage Page => page;

    public bool IsOpen => isOpen;

    public bool ShowsPitch => page == TrialPromptPage.Pitch;

    public bool ShowsLanguages => page == TrialPromptPage.Languages;

    public bool ShowsSignIn => page == TrialPromptPage.SignIn;

    public bool HasEnded => account.TrialHasEnded;

    public bool OffersTheCalls => !HasEnded && canStart;

    public bool AsksToSignIn => !OffersTheCalls;

    public string Title => HasEnded ? L.T("Your 3 free calls are used") : L.T("Get your calls transcribed, free");

    public string Lead => HasEnded
        ? L.T("Keep going, still free: sign in with your email for up to 3 hours of transcripts a day.")
        : TrialOffer.Lead;

    public string Privacy => TrialOffer.Privacy;

    public bool SwitchesService => OffersTheCalls && library.AI.Service == AIService.Own;

    public string? Notice => notice;

    public bool HasNotice => notice is not null;

    public string StartLabel => recordingID is null ? L.T("Try 3 Calls Free") : L.T("Transcribe This Call");

    public bool IsStarting => isStarting;

    public bool IsIdle => !isStarting;

    public bool StartIsDefault => isOpen && ShowsPitch && OffersTheCalls;

    public bool SignInIsDefault => isOpen && ShowsPitch && AsksToSignIn;

    public string TermsNotice => L.T("By continuing you accept the [Terms of Service]({0}) and the [Privacy Policy]({1}).",
        account.TermsURL.AbsoluteUri, account.PrivacyURL.AbsoluteUri);

    public IReadOnlyList<Languages.Choice> AllLanguages => allLanguages ??= Languages.All();

    public void OpenLink(string link) => links.Open(link);

    public void Appear(TrialPrompt prompt)
    {
        recordingID = prompt.RecordingID;
        page = TrialPromptPage.Pitch;
        isStarting = false;
        canStart = true;
        notice = null;
        isOpen = true;
        wasSignedIn = account.IsSignedIn;
        Changed("");
        if (wasSignedIn) Dismiss();
        else FocusWanted?.Invoke();
    }

    public void Disappear()
    {
        isOpen = false;
        ChangedAll(nameof(IsOpen), nameof(StartIsDefault), nameof(SignInIsDefault));
    }

    public void ShowLanguages() => Show(TrialPromptPage.Languages);

    public void ShowSignIn() => Show(TrialPromptPage.SignIn);

    public void Back() => Show(TrialPromptPage.Pitch);

    public void Cancel()
    {
        if (!ShowsPitch) Back();
        else if (!isStarting) Leave();
    }

    public async void Start()
    {
        if (isStarting || !OffersTheCalls) return;
        isStarting = true;
        notice = null;
        Changed("");
        var answer = await account.StartTrialAsync();
        isStarting = false;
        switch (answer)
        {
            case TrialStart.Started:
                await CarryOn();
                return;
            case TrialStart.Refused refused:
                notice = refused.Message;
                canStart = false;
                break;
            case TrialStart.Failed failed:
                notice = failed.Message;
                break;
        }
        Changed("");
        FocusWanted?.Invoke();
    }

    public void Leave()
    {
        TrialOffer.MarkDismissed(afterTheEnd: HasEnded, settings);
        Dismiss();
    }

    public void Dispose()
    {
        account.Changed -= ShowLater;
        library.AI.Changed -= ShowLater;
        Account.Dispose();
    }

    private void Show(TrialPromptPage shown)
    {
        page = shown;
        Changed("");
        FocusWanted?.Invoke();
    }

    private async Task CarryOn()
    {
        if (account.Models.Count == 0) await account.RefreshAsync();
        library.UseDigisensus();
        if (recordingID is { } id && library.Recording(id) is { } recording)
        {
            owner.Focus(id);
            if (recording.TranscriptStatus != TranscriptStatus.Done) owner.Transcribe(recording, summarizeAfter: true);
            else if (recording.SummaryLong is null) owner.Summarize(recording);
        }
        Leave();
    }

    private void Dismiss() => library.TrialPrompt = null;

    private void ShowLater() => dispatcher.BeginInvoke(Show);

    private void Show()
    {
        var signedIn = account.IsSignedIn;
        var justSignedIn = isOpen && signedIn && !wasSignedIn;
        wasSignedIn = signedIn;
        if (justSignedIn) _ = CarryOn();
        else Changed("");
    }
}
