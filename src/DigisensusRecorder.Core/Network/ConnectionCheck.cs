namespace DigisensusRecorder.Core;

public static class ConnectionCheck
{
    private const int OfferedModelLimit = 12;

    public static async Task<string> RunAsync(
        IAIServiceSettings settings, AIPurpose purpose, AppHttp http, AppVersion appVersion, CancellationToken cancellation = default)
    {
        var healthChecks = ServerAddress.HealthChecks(settings.Server);
        if (healthChecks.Count == 0) return L.T("Not a valid URL.");
        var warning = ServerAddress.SendsKeyInTheClear(settings)
            ? " " + L.T("Warning: this address is http, so the API key travels unencrypted.")
            : "";
        var listed = await ModelList.FetchAsync(settings, purpose, http, appVersion, cancellation).ConfigureAwait(false);
        if (listed.Status == 200)
        {
            return (settings.Provider == AIProvider.Digisensus ? L.T("Connected.") : Describe(listed.Names, settings.Model, purpose)) + warning;
        }
        if (listed.Status is 401 or 403) return Failure(settings.Server, listed.Status);
        int? healthStatus = null;
        foreach (var health in healthChecks)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, health);
            request.Authorize(settings.ApiKey, settings.Provider, settings.Api(purpose), appVersion);
            int? status = null;
            try
            {
                status = (await http.SendAsync(request, TimeSpan.FromSeconds(6), cancellation).ConfigureAwait(false)).Status;
            }
            catch (HttpRequestException)
            {
            }
            if (status == 200) return L.T("Connected.") + warning;
            healthStatus ??= status;
        }
        return Failure(settings.Server, listed.Status ?? healthStatus);
    }

    public static string Describe(IReadOnlyList<string> names, string model, AIPurpose purpose)
    {
        if (model.Length == 0) return L.T("Connected, but no model is chosen. Choose one in Settings › Transcription & AI.");
        if (names.Count == 0) return L.T("Connected.");
        if (names.Contains(model)) return L.T("Connected; model “{0}” is available.", model);
        var offered = ModelList.Offered(names, purpose);
        var shown = string.Join(", ", offered.Take(OfferedModelLimit)) + (offered.Count > OfferedModelLimit ? ", …" : "");
        return L.T("Connected, but it has no model “{0}”. It offers: {1}.", model, shown);
    }

    public static string Failure(string server, int? status) => status switch
    {
        null => L.T("No answer from {0}.", server),
        401 or 403 => L.T("{0} refused the API key.", server),
        _ => L.T("{0} answered {1}. Check the server address.", server, status),
    };
}
