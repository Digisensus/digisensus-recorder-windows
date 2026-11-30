using System.Text.Json;

namespace DigisensusRecorder.Core;

public enum AIProvider
{
    Digisensus,
    Custom,
}

public static class AIProviderExtensions
{
    public static string RawValue(this AIProvider provider) => provider == AIProvider.Digisensus ? "digisensus" : "custom";

    public static AIProvider? FromRawValue(string? rawValue) => rawValue switch
    {
        "digisensus" => AIProvider.Digisensus,
        "custom" => AIProvider.Custom,
        _ => null,
    };

    public static bool ExplainsRefusal(int status) => status is 401 or 402 or 403 or 426 or 429;

    public static bool EndsTrial(this AIProvider provider, int status, JsonElement? error) =>
        provider == AIProvider.Digisensus && status == 402 && error?.Str("code") == "trial_ended";
}
