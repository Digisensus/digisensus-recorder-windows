namespace DigisensusRecorder.Core;

public interface IAIServiceSettings
{
    AIProvider Provider { get; }

    string Preset { get; }

    string Server { get; }

    string ApiKey { get; }

    string Model { get; }
}

public sealed record TranscriptionSettings : IAIServiceSettings
{
    public const string DefaultServer = "http://localhost:8000/v1";

    public AIProvider Provider { get; init; } = AIProvider.Digisensus;
    public string Preset { get; init; } = AIPreset.Local.Id;
    public string Server { get; init; } = DefaultServer;
    public string ApiKey { get; init; } = "";
    public string Model { get; init; } = "whisper-1";
    public string Language { get; init; } = "";

    public TranscriptionSettings Using(AIPreset preset, IAIServiceSettings keyFrom)
    {
        var chosen = this with { Preset = preset.Id };
        return chosen with
        {
            Server = preset.DefaultServer(AIPurpose.Transcription),
            ApiKey = chosen.SharesService(keyFrom) ? keyFrom.ApiKey : "",
            Model = preset.SuggestedModel(AIPurpose.Transcription) ?? "",
        };
    }
}

public sealed record SummarySettings : IAIServiceSettings
{
    public const string DefaultServer = "http://localhost:9000/v1";

    public AIProvider Provider { get; init; } = AIProvider.Digisensus;
    public string Preset { get; init; } = AIPreset.Local.Id;
    public string Server { get; init; } = DefaultServer;
    public string ApiKey { get; init; } = "";
    public string Model { get; init; } = "qwen";

    public SummarySettings Using(AIPreset preset, IAIServiceSettings keyFrom)
    {
        var chosen = this with { Preset = preset.Id };
        return chosen with
        {
            Server = preset.DefaultServer(AIPurpose.Summary),
            ApiKey = chosen.SharesService(keyFrom) ? keyFrom.ApiKey : "",
            Model = preset.SuggestedModel(AIPurpose.Summary) ?? "",
        };
    }
}

public static class AIServiceSettingsExtensions
{
    public static AIPreset ServicePreset(this IAIServiceSettings settings, AIPurpose purpose) =>
        AIPreset.Named(settings.Preset) is { } preset && preset.Serves(purpose)
            ? preset
            : AIPreset.Matching(settings.Server, purpose);

    public static AIPresetAPI Api(this IAIServiceSettings settings, AIPurpose purpose) =>
        settings.Provider == AIProvider.Digisensus ? AIPresetAPI.OpenAICompatible : settings.ServicePreset(purpose).Api;

    public static bool SharesService(this IAIServiceSettings settings, IAIServiceSettings other) =>
        settings.Preset == other.Preset && AIPreset.Named(settings.Preset)?.Server is not null;

    public static bool IsSameService(this IAIServiceSettings settings, IAIServiceSettings other) =>
        settings.Provider == other.Provider && settings.Preset == other.Preset
        && settings.Server == other.Server && settings.ApiKey == other.ApiKey;
}
