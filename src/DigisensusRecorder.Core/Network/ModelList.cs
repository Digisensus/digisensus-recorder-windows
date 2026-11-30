namespace DigisensusRecorder.Core;

public sealed record ListedModels(int? Status, IReadOnlyList<string> Names);

public static class ModelList
{
    private static readonly string[] SpeechHints = ["whisper", "voxtral", "parakeet", "canary", "asr", "stt"];

    private static readonly string[] NotForChat =
    [
        "whisper", "transcribe", "tts", "embed", "dall-e", "image", "moderation", "realtime",
        "audio", "sora", "rerank", "voxtral", "parakeet", "babbage", "davinci", "ocr",
        "bge-", "minilm", "guard", "search", "vision",
    ];

    private static readonly string[] ChatHints = ["instruct", "chat"];

    public static async Task<ListedModels> FetchAsync(
        IAIServiceSettings settings, AIPurpose purpose, AppHttp http, AppVersion appVersion, CancellationToken cancellation = default)
    {
        var api = settings.Api(purpose);
        if (ServerAddress.Endpoint("v1/models", settings.Server) is not { } models) return new ListedModels(null, []);
        using var request = new HttpRequestMessage(HttpMethod.Get, api == AIPresetAPI.Anthropic ? ServerAddress.ListingAll(models) : models);
        request.Authorize(settings.ApiKey, settings.Provider, api, appVersion);
        HttpReply reply;
        try
        {
            reply = await http.SendAsync(request, TimeSpan.FromSeconds(6), cancellation).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            return new ListedModels(null, []);
        }
        if (reply.Status != 200) return new ListedModels(reply.Status, []);
        var listed = JsonRead.Object(reply.Body)?.Objs("data") ?? [];
        return new ListedModels(reply.Status,
            [.. listed.Select(model => model.Str("id")).OfType<string>().Select(WithoutResourcePrefix)]);
    }

    public static IReadOnlyList<string> Offered(IReadOnlyList<string> names, AIPurpose purpose)
    {
        var fitting = names.Where(name =>
        {
            var id = name.Lowercased();
            return purpose == AIPurpose.Transcription
                ? SpeechHints.Any(hint => id.Contains(hint, StringComparison.Ordinal))
                : !NotForChat.Any(hint => id.Contains(hint, StringComparison.Ordinal));
        }).ToList();
        return [.. (fitting.Count == 0 ? names : fitting).Distinct().Order(Comparer<string>.Create(Strings.LocalizedStandardCompare))];
    }

    public static string? LikelyChatModel(IReadOnlyList<string> names)
    {
        var fitting = names.Where(name => !NotForChat.Any(hint => name.Lowercased().Contains(hint, StringComparison.Ordinal)))
            .Order(Comparer<string>.Create(Strings.LocalizedStandardCompare)).ToList();
        return fitting.FirstOrDefault(name => ChatHints.Any(hint => name.Lowercased().Contains(hint, StringComparison.Ordinal)))
            ?? fitting.FirstOrDefault();
    }

    private static string WithoutResourcePrefix(string name) =>
        name.StartsWith("models/", StringComparison.Ordinal) ? name["models/".Length..] : name;
}
