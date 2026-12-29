namespace DigisensusRecorder.Core;

public sealed class AISettings
{
    public const string ServiceKey = "aiService";
    public const string AutoTranscribeKey = "autoTranscribe";
    public const string AutoSummarizeKey = "autoSummarize";
    public const string TranscriptionProviderKey = "transcriptionProvider";
    public const string TranscriptionPresetKey = "transcriptionPreset";
    public const string TranscriptionServerKey = "transcriptionServer";
    public const string TranscriptionModelKey = "transcriptionModel";
    public const string TranscriptionLanguageKey = "transcriptionLanguage";
    public const string SummaryProviderKey = "summaryProvider";
    public const string SummaryPresetKey = "summaryPreset";
    public const string SummaryServerKey = "summaryServer";
    public const string SummaryModelKey = "summaryModel";
    public const string ServerAddressesMigratedKey = "serverAddressesAreAPIRoots";

    private readonly ISettingsStore settings;
    private readonly ISecretStore secrets;
    private readonly Lock gate = new();

    private AIService service;
    private TranscriptionSettings transcription;
    private SummarySettings summary;
    private SubmissionSettings submission;
    private bool autoTranscribe;
    private bool autoSummarize;

    public AISettings(ISettingsStore settings, ISecretStore secrets)
    {
        this.settings = settings;
        this.secrets = secrets;
        service = AIServiceExtensions.FromRawValue(settings.GetString(ServiceKey)) ?? AIService.Digisensus;
        transcription = LoadTranscriptionSettings();
        autoTranscribe = settings.GetOptionalBool(AutoTranscribeKey) ?? true;
        summary = LoadSummarySettings();
        autoSummarize = settings.GetOptionalBool(AutoSummarizeKey) ?? true;
        submission = SubmissionSettings.Load(settings, secrets);
    }

    public event Action? Changed;

    public AIService Service
    {
        get => Locked(() => service);
        set
        {
            lock (gate)
            {
                service = value;
                settings.Set(ServiceKey, value.RawValue());
                ApplyService();
            }
            Changed?.Invoke();
        }
    }

    public TranscriptionSettings Transcription
    {
        get => Locked(() => transcription);
        set
        {
            lock (gate) SetTranscription(value);
            Changed?.Invoke();
        }
    }

    public SummarySettings Summary
    {
        get => Locked(() => summary);
        set
        {
            lock (gate) SetSummary(value);
            Changed?.Invoke();
        }
    }

    public SubmissionSettings Submission
    {
        get => Locked(() => submission);
        set
        {
            lock (gate)
            {
                value.Save(submission, settings, secrets);
                submission = value;
            }
            Changed?.Invoke();
        }
    }

    public bool AutoTranscribe
    {
        get => Locked(() => autoTranscribe);
        set
        {
            lock (gate)
            {
                autoTranscribe = value;
                settings.Set(AutoTranscribeKey, value);
            }
            Changed?.Invoke();
        }
    }

    public bool AutoSummarize
    {
        get => Locked(() => autoSummarize);
        set
        {
            lock (gate)
            {
                autoSummarize = value;
                settings.Set(AutoSummarizeKey, value);
            }
            Changed?.Invoke();
        }
    }

    public bool AutoProcess
    {
        get => AutoTranscribe && AutoSummarize;
        set
        {
            AutoTranscribe = value;
            AutoSummarize = value;
        }
    }

    public bool Choose(AIPreset preset, AIPurpose purpose)
    {
        lock (gate)
        {
            if (purpose == AIPurpose.Transcription)
            {
                if (transcription.Preset == preset.Id) return false;
                var chosen = transcription.Using(preset, summary);
                if (chosen.ApiKey.Length == 0) chosen = chosen with { ApiKey = StoredKey("transcription", preset.Id) };
                SetTranscription(chosen);
            }
            else
            {
                if (summary.Preset == preset.Id) return false;
                var chosen = summary.Using(preset, transcription);
                if (chosen.ApiKey.Length == 0) chosen = chosen with { ApiKey = StoredKey("summary", preset.Id) };
                SetSummary(chosen);
            }
        }
        Changed?.Invoke();
        return true;
    }

    private void ApplyService()
    {
        if (service == AIService.Off) return;
        var provider = service == AIService.Digisensus ? AIProvider.Digisensus : AIProvider.Custom;
        if (transcription.Provider != provider) SetTranscription(transcription with { Provider = provider });
        if (summary.Provider != provider) SetSummary(summary with { Provider = provider });
    }

    private void SetTranscription(TranscriptionSettings value)
    {
        var keyChanged = value.ApiKey != transcription.ApiKey;
        transcription = value;
        settings.Set(TranscriptionProviderKey, value.Provider.RawValue());
        settings.Set(TranscriptionPresetKey, value.Preset);
        settings.Set(TranscriptionServerKey, value.Server);
        settings.Set(TranscriptionModelKey, value.Model);
        settings.Set(TranscriptionLanguageKey, value.Language);
        if (!keyChanged) return;
        secrets.SetOrDelete(KeyAccount("transcription", value.Preset), value.ApiKey);
        if (summary.SharesService(value) && summary.ApiKey != value.ApiKey) SetSummary(summary with { ApiKey = value.ApiKey });
    }

    private void SetSummary(SummarySettings value)
    {
        var keyChanged = value.ApiKey != summary.ApiKey;
        summary = value;
        settings.Set(SummaryProviderKey, value.Provider.RawValue());
        settings.Set(SummaryPresetKey, value.Preset);
        settings.Set(SummaryServerKey, value.Server);
        settings.Set(SummaryModelKey, value.Model);
        if (!keyChanged) return;
        secrets.SetOrDelete(KeyAccount("summary", value.Preset), value.ApiKey);
        if (transcription.SharesService(value) && transcription.ApiKey != value.ApiKey)
        {
            SetTranscription(transcription with { ApiKey = value.ApiKey });
        }
    }

    public static string KeyAccount(string purpose, string preset) => $"{purpose}-api-key.{preset}";

    private string StoredKey(string purpose, string preset)
    {
        var account = KeyAccount(purpose, preset);
        if (secrets.Get(account) is { } key) return key;
        if (secrets.Get($"{purpose}-api-key") is not { } legacy) return "";
        secrets.SetOrDelete(account, legacy);
        secrets.Delete($"{purpose}-api-key");
        return legacy;
    }

    private void MigrateServerAddresses()
    {
        if (settings.GetBool(ServerAddressesMigratedKey)) return;
        foreach (var key in new[] { TranscriptionServerKey, SummaryServerKey })
        {
            if (settings.GetString(key) is { } address) settings.Set(key, ServerAddress.ApiRoot(address));
        }
        settings.Set(ServerAddressesMigratedKey, true);
    }

    private AIProvider Provider(string key) => AIProviderExtensions.FromRawValue(settings.GetString(key)) ?? AIProvider.Digisensus;

    private SummarySettings LoadSummarySettings()
    {
        MigrateServerAddresses();
        var defaults = new SummarySettings();
        var server = settings.GetString(SummaryServerKey) ?? defaults.Server;
        var preset = settings.GetString(SummaryPresetKey) ?? AIPreset.Matching(server, AIPurpose.Summary).Id;
        return defaults with
        {
            Provider = Provider(SummaryProviderKey),
            Server = AIPreset.Named(preset)?.Server ?? server,
            Preset = preset,
            ApiKey = StoredKey("summary", preset),
            Model = settings.GetString(SummaryModelKey) ?? defaults.Model,
        };
    }

    private TranscriptionSettings LoadTranscriptionSettings()
    {
        MigrateServerAddresses();
        var defaults = new TranscriptionSettings();
        var server = settings.GetString(TranscriptionServerKey) ?? defaults.Server;
        var preset = settings.GetString(TranscriptionPresetKey) ?? AIPreset.Matching(server, AIPurpose.Transcription).Id;
        return defaults with
        {
            Provider = Provider(TranscriptionProviderKey),
            Server = AIPreset.Named(preset)?.Server ?? server,
            Preset = preset,
            ApiKey = StoredKey("transcription", preset),
            Model = settings.GetString(TranscriptionModelKey) ?? defaults.Model,
            Language = settings.GetString(TranscriptionLanguageKey) ?? "",
        };
    }

    private T Locked<T>(Func<T> get)
    {
        lock (gate) return get();
    }
}
