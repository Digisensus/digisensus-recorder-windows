using System.Text.Json;

namespace DigisensusRecorder.Core;

public sealed class SubmissionClient(SubmissionSettings settings, AppHttp http, IRecordingAudio audio, IAppLog? log = null)
{
    private readonly IAppLog log = log ?? NoLog.Instance;

    public async Task SubmitAsync(Recording recording, string file, string key, CancellationToken cancellation = default)
    {
        if (!settings.IsReady || settings.Url is not { } url || SubmissionPayload.Object(settings.Payload) is not { } payload)
        {
            throw SubmissionError.NotSetUp();
        }
        var values = SubmissionPayload.Values(recording);
        IEnumerable<KeyValuePair<string, string>> fields = settings.SendsWholeJSON
            ? [new(settings.JSONField.Trim(), SubmissionPayload.Json(payload, values))]
            : SubmissionPayload.Fields(payload, values);

        var copy = CopyThatFits(file, cancellation);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new MultipartUpload(fields, settings.FileField.Trim(), recording.FileName, "audio/ogg", copy ?? file),
            };
            request.Headers.TryAddWithoutValidation("Accept", "application/json");
            request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
            if (settings.Token.Trim() is { Length: > 0 } token) request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");
            var reply = await http.SendAsync(request, TimeSpan.FromSeconds(3600), cancellation).ConfigureAwait(false);
            if (reply.Status is < 200 or > 299) throw SubmissionError.Refused(reply.Status, Explanation(reply.Body));
        }
        finally
        {
            if (copy is not null) UploadCopy.Delete(copy);
        }
    }

    private string? CopyThatFits(string file, CancellationToken cancellation)
    {
        try
        {
            return UploadCopy.ThatFits(settings.LargestMegabytes * 1_000_000L, file, audio, log, cancellation);
        }
        catch (UploadTooLargeException error)
        {
            throw SubmissionError.TooLarge(error.Limit);
        }
    }

    public static string Explanation(byte[] body)
    {
        if (JsonRead.Object(body) is not { } json)
        {
            var text = JsonRead.TextPrefix(body, 300).Trim();
            return text.StartsWith('<') ? "" : text;
        }
        string?[] stated = [json.Obj("error")?.Str("message") ?? json.Str("error"), json.Str("message")];
        var details = Texts(json.Member("messages") ?? json.Member("errors"));
        var explained = string.Join(" · ", stated.OfType<string>().Concat(details).Where(part => part.Length > 0));
        return explained.Length > 300 ? explained[..300] : explained;
    }

    private static IEnumerable<string> Texts(JsonElement? value) => value?.ValueKind switch
    {
        JsonValueKind.String => [value.Value.GetString() ?? ""],
        JsonValueKind.Array => value.Value.EnumerateArray().SelectMany(item => Texts(item)),
        JsonValueKind.Object => value.Value.EnumerateObject().SelectMany(member => Texts(member.Value)),
        _ => [],
    };
}
