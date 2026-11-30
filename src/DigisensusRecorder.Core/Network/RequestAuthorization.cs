namespace DigisensusRecorder.Core;

public static class RequestAuthorization
{
    private const string AnthropicVersion = "2023-06-01";

    public static void SetHeader(this HttpRequestMessage request, string name, string value)
    {
        request.Headers.Remove(name);
        request.Headers.TryAddWithoutValidation(name, value);
    }

    public static void Authorize(this HttpRequestMessage request, string apiKey, AIProvider provider, AppVersion appVersion)
    {
        if (apiKey.Length > 0) request.SetHeader("Authorization", $"Bearer {apiKey}");
        if (provider == AIProvider.Digisensus) appVersion.Tag(request);
    }

    public static void Authorize(this HttpRequestMessage request, string apiKey, AIProvider provider, AIPresetAPI api, AppVersion appVersion)
    {
        if (api != AIPresetAPI.Anthropic)
        {
            request.Authorize(apiKey, provider, appVersion);
            return;
        }
        if (apiKey.Length > 0) request.SetHeader("x-api-key", apiKey);
        request.SetHeader("anthropic-version", AnthropicVersion);
    }
}
