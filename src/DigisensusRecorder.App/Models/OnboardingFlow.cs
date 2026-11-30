using System.Windows.Threading;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public enum AIChoice
{
    Account,
    Own,
    Skip,
}

public sealed class ServiceDraft : Observable
{
    private AIPreset preset = AIPreset.Local;
    private string server = "";
    private string apiKey = "";

    public ServiceDraft(AIPurpose purpose)
    {
        Purpose = purpose;
        Services = ServicePicker.Entries([purpose]);
    }

    public AIPurpose Purpose { get; }

    public IReadOnlyList<PopUpEntry> Services { get; }

    public AIPreset Preset => preset;

    public string? PresetId
    {
        get => preset.Id;
        set
        {
            if (AIPreset.Named(value) is { } chosen) Choose(chosen);
        }
    }

    public string Server
    {
        get => server;
        set
        {
            if (Set(ref server, value ?? "")) Changed(nameof(IsComplete));
        }
    }

    public string ApiKey
    {
        get => apiKey;
        set => Set(ref apiKey, value ?? "");
    }

    public string TrimmedServer => Server.Trim();

    public bool IsComplete => preset != AIPreset.Other || TrimmedServer.Length > 0;

    public bool HasFixedServer => preset.Server is not null;

    public string FixedServerHost =>
        preset.Server is { } address ? Uri.TryCreate(address, UriKind.Absolute, out var url) ? url.Host : address : "";

    public string FixedServer => preset.Server ?? "";

    public string AddressPrompt => preset.AddressPrompt(Purpose);

    public string KeyPrompt => preset.KeyPrompt;

    public void Choose(AIPreset chosen)
    {
        if (chosen == preset) return;
        Fill(chosen, "", "");
    }

    public void Fill(AIPreset chosen, string address, string key)
    {
        preset = chosen;
        server = address;
        apiKey = key;
        Changed("");
    }
}

public sealed class OnboardingFlow : Observable, IDisposable
{
    public const string DoneKey = LanguageOffer.OnboardingDoneKey;
    public const string OnceMoreKey = "showIntroOnNextStart";
    public const int StepCount = 6;

    private const string LanguageChosenKey = "onboardingLanguageChosen";
    private const int AISetupStepIndex = 4;

    private readonly ISettingsStore settings;
    private readonly AppLanguageSettings language;
    private readonly LibraryStore library;
    private readonly DigisensusAccount account;
    private readonly Action relaunch;
    private readonly Action refreshLater;
    private readonly Action showOfferLater;
    private int step;
    private bool signsInNow;
    private AIChoice aiChoice = AIChoice.Account;
    private bool autoRecord = true;
    private bool openAtLogin = true;

    public OnboardingFlow(AppServices services, Action relaunch, Dispatcher dispatcher)
    {
        settings = services.Settings;
        language = services.Language;
        library = services.Library;
        account = services.Account;
        this.relaunch = relaunch;
        Recorder = services.Recorder;
        Permissions = services.Permissions;
        Account = new AccountViewModel(services.Account, services.Settings, services.Shell, dispatcher);
        Languages = [.. AppLanguage.ByNativeName.Select(code => new LanguageChoice(code, AppLanguage.NativeName(code), code == language.InUse))];
        TranscriptionService.PropertyChanged += (_, _) => DraftsChanged();
        SummaryService.PropertyChanged += (_, _) => DraftsChanged();
        Recorder.PropertyChanged += RecorderChanged;
        Permissions.PropertyChanged += PermissionsChanged;
        refreshLater = () => dispatcher.BeginInvoke(() => Changed(nameof(ConnectionStatus)));
        library.Changed += refreshLater;
        showOfferLater = () => dispatcher.BeginInvoke(() => ChangedAll(nameof(OffersTrial), nameof(AccountOffer)));
        account.Changed += showOfferLater;
        if (settings.GetBool(LanguageChosenKey))
        {
            settings.Remove(LanguageChosenKey);
            step = 1;
        }
    }

    public static bool ResumesAfterLanguageChoice(ISettingsStore settings) => settings.GetBool(LanguageChosenKey);

    public static bool IsDue(ISettingsStore settings)
    {
        var onceMore = settings.GetBool(OnceMoreKey);
        if (onceMore) settings.Remove(OnceMoreKey);
        return onceMore || ResumesAfterLanguageChoice(settings) || Environment.GetEnvironmentVariable("DSREC_ONBOARDING") is not null
            || !settings.GetBool(DoneKey);
    }

    public RecorderModel Recorder { get; }

    public Permissions Permissions { get; }

    public AccountViewModel Account { get; }

    public IReadOnlyList<LanguageChoice> Languages { get; }

    public ServiceDraft TranscriptionService { get; } = new(AIPurpose.Transcription);

    public ServiceDraft SummaryService { get; } = new(AIPurpose.Summary);

    public Action Finish { get; set; } = () => { };

    public int Step
    {
        get => step;
        set
        {
            if (!Set(ref step, Math.Clamp(value, 0, StepCount - 1))) return;
            if (step == AISetupStepIndex) _ = account.LoadTrialOfferAsync();
            Changed("");
        }
    }

    public AIChoice AIChoice
    {
        get => aiChoice;
        set
        {
            if (Set(ref aiChoice, value)) ChangedAll(nameof(PrimaryLabel));
        }
    }

    public bool AutoRecord
    {
        get => autoRecord;
        set => Set(ref autoRecord, value);
    }

    public bool OpenAtLogin
    {
        get => openAtLogin;
        set => Set(ref openAtLogin, value);
    }

    public bool ShowsFooter => Step > 0;

    public bool PrimaryIsDefault => Step != AISetupStepIndex;

    public IReadOnlyList<StepDot> StepDots => [.. Enumerable.Range(0, StepCount).Select(index => new StepDot(index <= Step, index == Step))];

    public string ClockText => DateTime.Now.ToString("ddd", System.Globalization.CultureInfo.CurrentCulture) + " "
        + DateTime.Now.ToString("t", System.Globalization.CultureInfo.CurrentCulture);

    public bool ShowsDuration => Step == 1;

    public string StepLabel => L.T("Step {0} of {1}", Step + 1, StepCount);

    public string PrimaryLabel => Step switch
    {
        1 => L.T("Get Started"),
        AISetupStepIndex when AIChoice == AIChoice.Skip => L.T("Skip for Now"),
        StepCount - 1 => L.T("Open Digisensus Recorder"),
        _ => L.T("Continue"),
    };

    public bool ShowsArrow => Step == 1;

    public string PermissionsHint
    {
        get
        {
            if (Step != 3 || !Permissions.RequiredGranted) return "";
            return Recorder.AudioTest is AudioTest.Done { Me: true, Them: true } ? L.T("All set") : L.T("Test recording to be sure");
        }
    }

    public string AccountLabel => AIService.Digisensus.Label();

    public bool OffersTrial => account.OffersTrial;

    public string AccountOffer => OffersTrial
        ? L.T("Free: transcripts and summaries for up to 3 hours of calls a day, in 100 languages. Try your first 3 calls without signing up.")
        : L.T("Free daily credit. Sign in with your email, no password.");

    public string TrialLead => TrialOffer.Lead;

    public string TrialPrivacy => TrialOffer.Privacy;

    public bool SignsInNow
    {
        get => signsInNow;
        set
        {
            if (value) ChooseSigningIn(true);
        }
    }

    public bool TriesFirst
    {
        get => !signsInNow;
        set
        {
            if (value) ChooseSigningIn(false);
        }
    }

    public string OwnLabel => AIService.Own.Label();

    public bool SummaryUsesTranscriptionKey =>
        SummaryService.Preset == TranscriptionService.Preset && SummaryService.Preset.Server is not null;

    public bool CanTestConnection => TranscriptionService.IsComplete && SummaryService.IsComplete;

    public string ConnectionStatus => (library.ConnectionStatus, library.SummaryConnectionStatus) switch
    {
        (null, null) => L.T("Other server takes any OpenAI-compatible API. Models and language can be changed later in Settings."),
        var (transcription, summary) => L.T("Transcription: {0}  Summaries: {1}", transcription ?? "…", summary ?? "…"),
    };

    public string MeStatus => Recorder.AudioTest switch
    {
        AudioTest.Running => L.T("Listening…"),
        AudioTest.Failed failed => failed.Message,
        AudioTest.Done done => done.Me ? L.T("Heard you") : L.T("No sound, check your microphone"),
        _ => L.T("Say something"),
    };

    public string ThemStatus => Recorder.AudioTest switch
    {
        AudioTest.Running => L.T("Listening…"),
        AudioTest.Failed failed => failed.Message,
        AudioTest.Done done => done.Them ? L.T("Heard system audio") : L.T("No sound, check your speakers"),
        _ => L.T("Plays a short chime"),
    };

    public bool? MeHeard => Heard(done => done.Me);

    public bool? ThemHeard => Heard(done => done.Them);

    public string TestLabel => Recorder.IsTesting ? L.T("Testing…") : L.T("Test");

    public string TestNote =>
        Recorder.AudioTest is AudioTest.Done { Me: true, Them: true } ? L.T("Both sides work") : L.T("5 seconds, nothing saved");

    public bool CanTest => !Recorder.IsTesting && !Recorder.IsRecording && !Recorder.IsBusy;

    public string MicrophoneDetail => Permissions.Microphone
        ? L.T("Records your side of the conversation.")
        : L.T("Turn on Microphone access and “Let desktop apps access your microphone” in Windows Settings › Privacy & security › Microphone.");

    public string SystemAudioDetail => Recorder.RecordsWholeSystem
        ? L.T("This PC can't record one app at a time, so calls are recorded with all the sound the PC plays.")
        : L.T("Records the other side from the calling app.");

    public void Back() => Step -= 1;

    private void ChooseSigningIn(bool now)
    {
        if (signsInNow == now) return;
        signsInNow = now;
        ChangedAll(nameof(SignsInNow), nameof(TriesFirst));
    }

    public void Advance()
    {
        if (Step == StepCount - 1) Finish();
        else Step += 1;
    }

    public void ChooseLanguage(string code)
    {
        LanguageOffer.MarkMade(settings);
        if (code == language.InUse)
        {
            Step = 1;
            return;
        }
        language.Apply(code);
        settings.Set(LanguageChosenKey, true);
        relaunch();
    }

    public void KeepCurrentSettings()
    {
        AIChoice = library.AI.Service switch
        {
            AIService.Digisensus => AIChoice.Account,
            AIService.Own => AIChoice.Own,
            _ => AIChoice.Skip,
        };
        Keep(library.AI.Transcription, TranscriptionService);
        Keep(library.AI.Summary, SummaryService);
        AutoRecord = Recorder.AutoRecord;
        OpenAtLogin = Recorder.LaunchAtLogin;
    }

    public void TestConnection()
    {
        OnboardingSetup.ApplyOwnService(this, library);
        _ = library.CheckConnectionAsync();
        _ = library.CheckSummaryConnectionAsync();
    }

    public void Dispose()
    {
        Recorder.PropertyChanged -= RecorderChanged;
        Permissions.PropertyChanged -= PermissionsChanged;
        library.Changed -= refreshLater;
        account.Changed -= showOfferLater;
        Account.Dispose();
    }

    private static void Keep(IAIServiceSettings saved, ServiceDraft draft)
    {
        var preset = saved.ServicePreset(draft.Purpose);
        draft.Fill(preset, preset.Server is null ? saved.Server : "", saved.ApiKey);
    }

    private bool? Heard(Func<AudioTest.Done, bool> side) => Recorder.AudioTest switch
    {
        AudioTest.Done done => side(done),
        AudioTest.Failed => false,
        _ => null,
    };

    private void DraftsChanged() => ChangedAll(nameof(SummaryUsesTranscriptionKey), nameof(CanTestConnection));

    private void RecorderChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs change)
    {
        if (change.PropertyName is nameof(RecorderModel.AudioTest) or nameof(RecorderModel.IsRecording) or nameof(RecorderModel.IsBusy)
            or nameof(RecorderModel.RecordsWholeSystem))
        {
            ChangedAll(nameof(MeStatus), nameof(ThemStatus), nameof(MeHeard), nameof(ThemHeard), nameof(TestLabel), nameof(TestNote),
                nameof(CanTest), nameof(PermissionsHint), nameof(SystemAudioDetail));
        }
    }

    private void PermissionsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs change) =>
        ChangedAll(nameof(PermissionsHint), nameof(MicrophoneDetail));
}

public sealed record LanguageChoice(string Code, string Name, bool IsCurrent);

public sealed record StepDot(bool IsReached, bool IsCurrent);

public static class OnboardingSetup
{
    public static void ApplyOwnService(OnboardingFlow flow, LibraryStore library)
    {
        library.AI.Service = AIService.Own;
        var transcription = flow.TranscriptionService;
        var summary = flow.SummaryService;
        library.Choose(transcription.Preset, AIPurpose.Transcription);
        library.Choose(summary.Preset, AIPurpose.Summary);
        if (transcription.Preset.Server is null && transcription.TrimmedServer.Length > 0)
        {
            library.AI.Transcription = library.AI.Transcription with { Server = transcription.TrimmedServer };
        }
        if (summary.Preset.Server is null && summary.TrimmedServer.Length > 0)
        {
            library.AI.Summary = library.AI.Summary with { Server = summary.TrimmedServer };
        }
        library.AI.Transcription = library.AI.Transcription with { ApiKey = transcription.ApiKey };
        library.AI.Summary = library.AI.Summary with { ApiKey = flow.SummaryUsesTranscriptionKey ? transcription.ApiKey : summary.ApiKey };
    }

    public static void Apply(OnboardingFlow flow, RecorderModel model, ISettingsStore settings)
    {
        var library = model.Library;
        switch (flow.AIChoice)
        {
            case AIChoice.Account:
                library.AI.Service = AIService.Digisensus;
                break;
            case AIChoice.Own:
                ApplyOwnService(flow, library);
                break;
            default:
                library.AI.Service = AIService.Off;
                break;
        }
        model.AutoRecord = flow.AutoRecord;
        model.LaunchAtLogin = flow.OpenAtLogin;
        settings.Set(OnboardingFlow.DoneKey, true);
    }
}
