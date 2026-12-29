namespace DigisensusRecorder.Core;

public sealed record SubmissionSettings
{
    public const string Example = """
        {
          "company_id": "",
          "account_id": "",
          "channel": "call",
          "conversation_timestamp": "{{call_timestamp}}",
          "metadata": {
            "app": "{{app_name}}"
          }
        }
        """;

    public const string EnabledKey = "submissionEnabled";
    public const string AutoKey = "submissionAuto";
    public const string EndpointKey = "submissionEndpoint";
    public const string PayloadKey = "submissionPayload";
    public const string WholeJSONKey = "submissionWholeJSON";
    public const string JSONFieldKey = "submissionJSONField";
    public const string FileFieldKey = "submissionFileField";
    public const string LargestMegabytesKey = "submissionLargestMB";
    public const string TokenSecret = "submission-token";

    public bool IsEnabled { get; init; }

    public bool SubmitsNewCalls { get; init; }

    public string Endpoint { get; init; } = "";

    public string Token { get; init; } = "";

    public string Payload { get; init; } = Example;

    public bool SendsWholeJSON { get; init; }

    public string JSONField { get; init; } = "payload";

    public string FileField { get; init; } = "audio_file";

    public int LargestMegabytes { get; init; } = 95;

    public Uri? Url =>
        Uri.TryCreate(Endpoint.Trim(), UriKind.Absolute, out var url) && url.Scheme is "http" or "https" && url.Host.Length > 0 ? url : null;

    public bool IsReady =>
        Url is not null && SubmissionPayload.IsObject(Payload) && FileField.Trim().Length > 0 && (!SendsWholeJSON || JSONField.Trim().Length > 0);

    public bool IsOn => IsEnabled && IsReady;

    public SubmissionSettings MovedTo(string endpoint)
    {
        var moved = this with { Endpoint = endpoint };
        return Url is { } url && Origin(url) != Origin(moved.Url) ? moved with { Token = "", SubmitsNewCalls = false } : moved;
    }

    private static string? Origin(Uri? url) => url?.GetComponents(UriComponents.SchemeAndServer | UriComponents.StrongPort, UriFormat.UriEscaped);

    public static SubmissionSettings Load(ISettingsStore settings, ISecretStore secrets)
    {
        var standard = new SubmissionSettings();
        return new SubmissionSettings
        {
            IsEnabled = settings.GetBool(EnabledKey),
            SubmitsNewCalls = settings.GetBool(AutoKey),
            Endpoint = settings.GetString(EndpointKey) ?? standard.Endpoint,
            Token = secrets.Get(TokenSecret) ?? "",
            Payload = settings.GetString(PayloadKey) ?? standard.Payload,
            SendsWholeJSON = settings.GetBool(WholeJSONKey),
            JSONField = settings.GetString(JSONFieldKey) ?? standard.JSONField,
            FileField = settings.GetString(FileFieldKey) ?? standard.FileField,
            LargestMegabytes = settings.GetInteger(LargestMegabytesKey) is > 0 and <= 2000 and var megabytes ? (int)megabytes : standard.LargestMegabytes,
        };
    }

    public void Save(SubmissionSettings old, ISettingsStore settings, ISecretStore secrets)
    {
        settings.Set(EnabledKey, IsEnabled);
        settings.Set(AutoKey, SubmitsNewCalls);
        settings.Set(EndpointKey, Endpoint);
        settings.Set(PayloadKey, Payload);
        settings.Set(WholeJSONKey, SendsWholeJSON);
        settings.Set(JSONFieldKey, JSONField);
        settings.Set(FileFieldKey, FileField);
        settings.Set(LargestMegabytesKey, (long)LargestMegabytes);
        if (Token != old.Token) secrets.SetOrDelete(TokenSecret, Token);
    }
}
