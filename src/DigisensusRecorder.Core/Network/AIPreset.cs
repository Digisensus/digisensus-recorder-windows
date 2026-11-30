namespace DigisensusRecorder.Core;

public enum AIPurpose
{
    Transcription,
    Summary,
}

public enum AIPresetPlace
{
    ThisComputer,
    Cloud,
    Anywhere,
}

public enum AIPresetAPI
{
    OpenAICompatible,
    Anthropic,
}

public sealed record AIPreset(
    string Id,
    string Name,
    AIPresetPlace Place,
    string? Server,
    bool Transcribes,
    AIPresetAPI Api = AIPresetAPI.OpenAICompatible,
    string? TranscriptionModel = null,
    string? SummaryModel = null)
{
    private static readonly string[] LocalHosts = ["localhost", "127.0.0.1", "::1"];

    public static AIPreset Local { get; } = new("local", L.T("Local server"), AIPresetPlace.ThisComputer, null, true,
        TranscriptionModel: "whisper-1");

    public static AIPreset Other { get; } = new("other", L.T("Other server"), AIPresetPlace.Anywhere, null, true,
        TranscriptionModel: "whisper-1");

    public static IReadOnlyList<AIPreset> All { get; } =
    [
        Local,
        new("ollama", "Ollama", AIPresetPlace.ThisComputer, "http://localhost:11434/v1", false),
        new("lmstudio", "LM Studio", AIPresetPlace.ThisComputer, "http://localhost:1234/v1", false),
        new("openai", "OpenAI", AIPresetPlace.Cloud, "https://api.openai.com/v1", true,
            TranscriptionModel: "whisper-1", SummaryModel: "gpt-6-luna"),
        new("anthropic", "Anthropic", AIPresetPlace.Cloud, "https://api.anthropic.com/v1", false,
            Api: AIPresetAPI.Anthropic, SummaryModel: "claude-haiku-5-5"),
        new("gemini", "Google Gemini", AIPresetPlace.Cloud, "https://generativelanguage.googleapis.com/v1beta/openai", false,
            SummaryModel: "gemini-flash-latest"),
        new("mistral", "Mistral", AIPresetPlace.Cloud, "https://api.mistral.ai/v1", true,
            TranscriptionModel: "voxtral-mini-latest", SummaryModel: "mistral-small-latest"),
        new("groq", "Groq", AIPresetPlace.Cloud, "https://api.groq.com/openai/v1", true,
            TranscriptionModel: "whisper-large-v3-turbo"),
        new("together", "Together AI", AIPresetPlace.Cloud, "https://api.together.xyz/v1", true,
            TranscriptionModel: "openai/whisper-large-v3"),
        new("deepseek", "DeepSeek", AIPresetPlace.Cloud, "https://api.deepseek.com/v1", false,
            SummaryModel: "deepseek-chat"),
        new("xai", "xAI", AIPresetPlace.Cloud, "https://api.x.ai/v1", false),
        new("openrouter", "OpenRouter", AIPresetPlace.Cloud, "https://openrouter.ai/api/v1", false),
        Other,
    ];

    public static AIPreset? Named(string? id) => All.FirstOrDefault(preset => preset.Id == id);

    public static IReadOnlyList<AIPreset> Choices(IEnumerable<AIPurpose> purposes, AIPresetPlace place) =>
        [.. All.Where(preset => preset.Place == place && purposes.All(preset.Serves))];

    public static AIPreset Matching(string server, AIPurpose purpose)
    {
        var models = ServerAddress.Endpoint("v1/models", server);
        if (models is not null && All.FirstOrDefault(preset => preset.Serves(purpose) && preset.Server is { } fixedServer
                && ServerAddress.Endpoint("v1/models", fixedServer)?.AbsoluteUri == models.AbsoluteUri) is { } match)
        {
            return match;
        }
        var host = models?.DnsSafeHost.ToLowerInvariant() ?? "localhost";
        return LocalHosts.Contains(host) ? Local : Other;
    }

    public bool Serves(AIPurpose purpose) => purpose == AIPurpose.Summary || Transcribes;

    public string? SuggestedModel(AIPurpose purpose) => purpose == AIPurpose.Transcription ? TranscriptionModel : SummaryModel;

    public string DefaultServer(AIPurpose purpose)
    {
        if (Server is not null) return Server;
        if (this != Local) return "";
        return purpose == AIPurpose.Transcription ? TranscriptionSettings.DefaultServer : SummarySettings.DefaultServer;
    }

    public string AddressPrompt(AIPurpose purpose) => this == Local ? DefaultServer(purpose) : "https://api.example.com/v1";

    public string KeyPrompt => Place == AIPresetPlace.Cloud ? L.T("Required") : L.T("Optional");
}
