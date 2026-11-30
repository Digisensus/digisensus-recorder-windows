using System.Windows.Input;
using System.Windows.Threading;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public sealed class AISettingsViewModel : Observable
{
    private readonly LibraryStore library;
    private readonly ISettingsStore settings;
    private IReadOnlyList<PopUpEntry> spokenLanguages;
    private TrialStatus? trialStatus;

    public AISettingsViewModel(
        LibraryStore library, ISettingsStore settings, AppLanguageSettings language, AppHttp http, AppVersion appVersion,
        ILinkOpener links, Dispatcher dispatcher)
    {
        this.library = library;
        this.settings = settings;
        Account = new AccountViewModel(library.Account, settings, links, dispatcher);
        Transcription = new OwnServiceViewModel(library, AIPurpose.Transcription, http, appVersion, dispatcher);
        Summary = new OwnServiceViewModel(library, AIPurpose.Summary, http, appVersion, dispatcher);
        SummaryLanguages =
        [
            PopUpEntry.Item(Core.SummaryLanguage.FollowsApp, L.T("App language ({0})", AppLanguage.NativeName(language.InUse))),
            PopUpEntry.Item(Core.SummaryLanguage.MatchesCall, L.T("Same as the call")),
            PopUpEntry.Separator,
            .. AppLanguage.ByNativeName.Select(code => PopUpEntry.Item(code, AppLanguage.NativeName(code))),
        ];
        spokenLanguages = SpokenLanguageChoices();
        trialStatus = library.TrialStatus;
        TryCallsFree = new Command(() => library.TrialPrompt = new TrialPrompt());
        library.AI.Changed += () => dispatcher.BeginInvoke(Show);
        library.Account.Changed += () => dispatcher.BeginInvoke(() =>
        {
            ChangedAll(nameof(ShowsInvite));
            ShowTrial();
        });
        library.Changed += () => dispatcher.BeginInvoke(ShowTrial);
    }

    public AccountViewModel Account { get; }

    public OwnServiceViewModel Transcription { get; }

    public OwnServiceViewModel Summary { get; }

    public string DigisensusLabel => AIService.Digisensus.Label();

    public string OwnLabel => AIService.Own.Label();

    public string OffLabel => AIService.Off.Label();

    public AIService Service
    {
        get => library.AI.Service;
        set
        {
            if (value != library.AI.Service) library.AI.Service = value;
        }
    }

    public bool IsDigisensus => Service == AIService.Digisensus;

    public bool IsOwn => Service == AIService.Own;

    public bool IsOff => Service == AIService.Off;

    public bool IsOn => !IsOff;

    public bool ShowsInvite => IsDigisensus && library.Account.IsSignedIn;

    public ICommand TryCallsFree { get; }

    public bool ShowsTrial => trialStatus is not null;

    public string TrialTitle => trialStatus?.Title ?? "";

    public string TrialDetail => trialStatus?.Detail ?? "";

    public bool OffersTrial => trialStatus is { IsOffer: true };

    public bool AutoProcess
    {
        get => library.AI.AutoProcess;
        set
        {
            if (value != library.AI.AutoProcess) library.AI.AutoProcess = value;
        }
    }

    public IReadOnlyList<PopUpEntry> SpokenLanguages => spokenLanguages;

    public string? SpokenLanguage
    {
        get => library.AI.Transcription.Language;
        set
        {
            var saved = library.AI.Transcription;
            if (value is not null && value != saved.Language) library.AI.Transcription = saved with { Language = value };
        }
    }

    public IReadOnlyList<PopUpEntry> SummaryLanguages { get; }

    public string? SummaryLanguage
    {
        get => Core.SummaryLanguage.Chosen(settings);
        set
        {
            if (value is null || value == Core.SummaryLanguage.Chosen(settings)) return;
            settings.Set(Core.SummaryLanguage.Key, value);
            Changed();
        }
    }

    private IReadOnlyList<PopUpEntry> SpokenLanguageChoices() =>
        [.. Languages.Choices(library.AI.Transcription.Language).Select(choice => PopUpEntry.Item(choice.Code, choice.Name))];

    private void Show()
    {
        var offered = SpokenLanguageChoices();
        if (!offered.SequenceEqual(spokenLanguages)) spokenLanguages = offered;
        trialStatus = library.TrialStatus;
        Changed("");
    }

    private void ShowTrial()
    {
        var status = library.TrialStatus;
        if (status == trialStatus) return;
        trialStatus = status;
        ChangedAll(nameof(ShowsTrial), nameof(TrialTitle), nameof(TrialDetail), nameof(OffersTrial));
    }
}
