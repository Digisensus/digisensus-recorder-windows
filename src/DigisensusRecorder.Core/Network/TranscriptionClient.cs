using System.Globalization;
using System.Text;
using System.Text.Json;

namespace DigisensusRecorder.Core;

public sealed record TranscriptionResult(IReadOnlyList<TranscriptionResult.Turn> Turns, string? Language)
{
    public sealed record Turn(TranscriptChannel Channel, double Start, double End, string Text, int? Speaker = null);
}

public sealed class TranscriptionError : Exception
{
    public enum Kind
    {
        BadServerURL,
        Server,
        UnreadableResponse,
        Unsplittable,
        TrialEnded,
        TooLarge,
    }

    private TranscriptionError(Kind reason, string message, int status = 0, string detail = "") : base(message)
    {
        Reason = reason;
        Status = status;
        Detail = detail;
    }

    public Kind Reason { get; }

    public int Status { get; }

    public string Detail { get; }

    public static TranscriptionError BadServerURL() =>
        new(Kind.BadServerURL, L.T("The transcription server address isn't a valid URL."));

    public static TranscriptionError Server(int code, string detail) => new(Kind.Server,
        AIProviderExtensions.ExplainsRefusal(code) ? detail : L.T("The transcription server answered {0}: {1}", code, detail),
        code, detail);

    public static TranscriptionError TrialEnded(string detail) => new(Kind.TrialEnded, detail, detail: detail);

    public static TranscriptionError TooLarge(long limit) => new(Kind.TooLarge,
        L.T("This recording is too large to transcribe. The limit is {0} MB.", limit / 1_000_000));

    public static TranscriptionError UnreadableResponse() =>
        new(Kind.UnreadableResponse, L.T("The transcription server sent a response the app doesn't understand."));

    public static TranscriptionError Unsplittable(string detail) => new(Kind.Unsplittable,
        L.T("This server doesn't separate speakers, and the recording's channels couldn't be split: {0}", detail), detail: detail);
}

public sealed class TranscriptionClient(
    TranscriptionSettings settings, AppHttp http, AppVersion appVersion, IRecordingAudio audio, IAppLog? log = null, TimeProvider? time = null)
{
    private const int LowestUploadBitrate = 24_000;
    private const int DigisensusChannelBitrate = 32_000;
    private const int OwnServerChannelBitrate = 12_000;

    private readonly IAppLog log = log ?? NoLog.Instance;
    private readonly TimeProvider time = time ?? TimeProvider.System;

    public TranscriptionSettings Settings { get; } = settings;

    public long LargestUpload { get; init; } = 95_000_000;

    public sealed record Job(string Id);

    public abstract record Poll
    {
        private Poll()
        {
        }

        public sealed record Running(double? WaitHint) : Poll;

        public sealed record Done(JsonElement Json) : Poll;

        public sealed record Failed(string Message) : Poll;
    }

    public static double? PollDelay(int polls) => polls switch
    {
        < 100 => 10,
        < 200 => 30,
        < 250 => 60,
        _ => null,
    };

    public async Task<TranscriptionResult> TranscribeAsync(string file, CancellationToken cancellation = default)
    {
        var response = Settings.Provider == AIProvider.Digisensus
            ? await RequestAsync(file, cancellation).ConfigureAwait(false)
            : JsonRead.EmptyObject;
        return await FinishAsync(response, file, RequestAsync, cancellation).ConfigureAwait(false);
    }

    public async Task<Job> SubmitAsync(string file, CancellationToken cancellation = default)
    {
        var (status, json) = await UploadAsync(file, "v1/audio/transcriptions/jobs", cancellation).ConfigureAwait(false);
        if (status != 202 || json.Str("id") is not { Length: > 0 } id) throw TranscriptionError.UnreadableResponse();
        return new Job(id);
    }

    public async Task<Poll> PollAsync(string jobID, CancellationToken cancellation = default)
    {
        if (ServerAddress.Endpoint($"v1/audio/transcriptions/jobs/{jobID}", Settings.Server) is not { } url)
        {
            throw TranscriptionError.BadServerURL();
        }
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Authorize(Settings.ApiKey, Settings.Provider, appVersion);
        var reply = await http.SendAsync(request, TimeSpan.FromSeconds(60), cancellation).ConfigureAwait(false);
        var json = JsonRead.Object(reply.Body);
        switch (reply.Status)
        {
            case 202:
                return new Poll.Running(json?.Num("poll_interval"));
            case 200:
                if (json is not { } answer) return new Poll.Running(null);
                if (answer.Str("status") == "failed")
                {
                    return new Poll.Failed(answer.Obj("error")?.Str("message") ?? L.T("Transcription failed. Please try again."));
                }
                return new Poll.Done(answer);
            case 404:
                return new Poll.Failed(L.T("The transcription job is no longer available. Try again."));
            case 408 or (>= 500 and <= 599):
                log.Write(string.Create(CultureInfo.InvariantCulture, $"job {jobID} poll answered {reply.Status}, trying again"));
                return new Poll.Running(null);
            case 429:
                return new Poll.Running((reply.Header("Retry-After") is { } retry ? Strings.Number(retry) : null) ?? 15);
            default:
                throw Refusal(reply, json);
        }
    }

    public async Task CancelAsync(string jobID)
    {
        if (ServerAddress.Endpoint($"v1/audio/transcriptions/jobs/{jobID}", Settings.Server) is not { } url) return;
        using var request = new HttpRequestMessage(HttpMethod.Delete, url);
        request.Authorize(Settings.ApiKey, Settings.Provider, appVersion);
        try
        {
            await http.SendAsync(request, TimeSpan.FromSeconds(20)).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
        }
    }

    public async Task<TranscriptionResult> FinishAsync(
        JsonElement response, string file, Func<string, CancellationToken, Task<JsonElement>> transcribeMono,
        CancellationToken cancellation = default)
    {
        if (LabelledTurns(response) is { } labelled)
        {
            return new TranscriptionResult(Coalesced(WithNearestSpeaker(labelled)), Language(response));
        }

        var turns = new List<TranscriptionResult.Turn>();
        var language = Language(response);
        TranscriptChannel[] channels = [TranscriptChannel.Them, TranscriptChannel.Me];
        for (var index = 0; index < channels.Length; index++)
        {
            var mono = ExtractChannel(index, file);
            try
            {
                var answer = await transcribeMono(mono, cancellation).ConfigureAwait(false);
                language ??= Language(answer);
                turns.AddRange(Segments(answer, channels[index]));
            }
            finally
            {
                TryDelete(mono);
            }
        }
        return new TranscriptionResult(Coalesced([.. turns.OrderBy(turn => turn.Start)]), language);
    }

    public async Task<JsonElement> SubmitAndWaitAsync(string file, CancellationToken cancellation = default)
    {
        var job = await SubmitAsync(file, cancellation).ConfigureAwait(false);
        var polls = 0;
        double? hint = null;
        while (PollDelay(polls) is { } delay)
        {
            await Task.Delay(TimeSpan.FromSeconds(Math.Max(delay, hint ?? 0)), time, cancellation).ConfigureAwait(false);
            polls++;
            switch (await PollAsync(job.Id, cancellation).ConfigureAwait(false))
            {
                case Poll.Running running:
                    hint = running.WaitHint;
                    break;
                case Poll.Done done:
                    return done.Json;
                case Poll.Failed failed:
                    throw TranscriptionError.Server(200, failed.Message);
            }
        }
        await CancelAsync(job.Id).ConfigureAwait(false);
        throw TranscriptionError.Server(504, L.T("Transcription did not finish in time."));
    }

    public Task<string> CheckConnectionAsync(CancellationToken cancellation = default) =>
        ConnectionCheck.RunAsync(Settings, AIPurpose.Transcription, http, appVersion, cancellation);

    private async Task<JsonElement> RequestAsync(string file, CancellationToken cancellation)
    {
        var (status, json) = await UploadAsync(file, "v1/audio/transcriptions", cancellation).ConfigureAwait(false);
        return status == 200 ? json : throw TranscriptionError.UnreadableResponse();
    }

    private async Task<(int Status, JsonElement Json)> UploadAsync(string file, string path, CancellationToken cancellation)
    {
        if (ServerAddress.Endpoint(path, Settings.Server) is not { } url) throw TranscriptionError.BadServerURL();
        var fields = new Dictionary<string, string>
        {
            ["model"] = Settings.Model,
            ["response_format"] = "verbose_json",
            ["timestamp_granularities[]"] = "segment",
        };
        if (Settings.Language.Length > 0) fields["language"] = Settings.Language;

        var copy = CopyThatFits(file, cancellation);
        try
        {
            return await SendAsync(copy ?? file, url, fields, cancellation).ConfigureAwait(false);
        }
        finally
        {
            if (copy is not null) TryDelete(copy);
        }
    }

    private async Task<(int Status, JsonElement Json)> SendAsync(
        string file, Uri url, IReadOnlyDictionary<string, string> fields, CancellationToken cancellation)
    {
        var boundary = $"digisensus-recorder-{Guid.NewGuid().ToString().ToUpperInvariant()}";
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new MultipartUpload(boundary, fields, file) };
        request.Authorize(Settings.ApiKey, Settings.Provider, appVersion);

        var reply = await http.SendAsync(request, TimeSpan.FromSeconds(3600), cancellation).ConfigureAwait(false);
        var json = JsonRead.Object(reply.Body);
        if (reply.Status is not (200 or 202)) throw Refusal(reply, json);
        return (reply.Status, json ?? throw TranscriptionError.UnreadableResponse());
    }

    private string? CopyThatFits(string file, CancellationToken cancellation)
    {
        if (Settings.Provider != AIProvider.Digisensus || new FileInfo(file).Length <= LargestUpload) return null;
        if (audio.Duration(file) is not { } duration || duration <= 0) throw TranscriptionError.TooLarge(LargestUpload);
        var bitrate = Math.Max(LowestUploadBitrate, (int)(LargestUpload * 8 / duration * 0.9));
        while (true)
        {
            cancellation.ThrowIfCancellationRequested();
            var copy = audio.Copy(file, bitrate, cancellation);
            var size = new FileInfo(copy).Length;
            if (size <= LargestUpload)
            {
                log.Write(string.Create(CultureInfo.InvariantCulture,
                    $"uploading a {bitrate / 1000} kbps copy of {Path.GetFileName(file)}, {size} bytes"));
                return copy;
            }
            TryDelete(copy);
            if (bitrate == LowestUploadBitrate) throw TranscriptionError.TooLarge(LargestUpload);
            bitrate = Math.Max(LowestUploadBitrate, (int)(bitrate * (double)LargestUpload / size * 0.9));
        }
    }

    private TranscriptionError Refusal(HttpReply reply, JsonElement? json)
    {
        var error = json?.Obj("error");
        var detail = error?.Str("message") ?? JsonRead.TextPrefix(reply.Body, 300);
        if (Settings.Provider.EndsTrial(reply.Status, error)) return TranscriptionError.TrialEnded(detail);
        appVersion.NoteRefusal(reply.Status);
        return TranscriptionError.Server(reply.Status, detail);
    }

    private static string? Language(JsonElement response) => response.Str("language") is { Length: > 0 } language ? language : null;

    private static List<TranscriptionResult.Turn>? LabelledTurns(JsonElement response)
    {
        foreach (var key in new[] { "dialogue", "segments" })
        {
            if (response.Objs(key) is not { Count: > 0 } items || !items.All(item => item.Str("speaker") is not null)) continue;
            var numbers = new Dictionary<string, int>();
            var turns = new List<TranscriptionResult.Turn>();
            foreach (var item in items)
            {
                var label = (item.Str("speaker") ?? "").Lowercased();
                if (label == "agent")
                {
                    if (Turn(item, TranscriptChannel.Me) is { } mine) turns.Add(mine);
                    continue;
                }
                if (Turn(item, TranscriptChannel.Them) is not { } turn) continue;
                if (label.StartsWith("speaker_", StringComparison.Ordinal))
                {
                    var number = numbers.GetValueOrDefault(label, numbers.Count);
                    numbers[label] = number;
                    turn = turn with { Speaker = number };
                }
                turns.Add(turn);
            }
            return turns;
        }
        return null;
    }

    private static List<TranscriptionResult.Turn> WithNearestSpeaker(List<TranscriptionResult.Turn> turns)
    {
        var known = turns.Where(turn => turn.Channel == TranscriptChannel.Them && turn.Speaker is not null).ToList();
        if (known.Count == 0) return turns;
        return [.. turns.Select(turn => turn.Channel == TranscriptChannel.Them && turn.Speaker is null
            ? turn with { Speaker = known.MinBy(other => Gap(other, turn))?.Speaker }
            : turn)];
    }

    private static double Gap(TranscriptionResult.Turn first, TranscriptionResult.Turn second) =>
        Math.Max(0, Math.Max(first.Start, second.Start) - Math.Min(first.End, second.End));

    private static IEnumerable<TranscriptionResult.Turn> Segments(JsonElement response, TranscriptChannel channel)
    {
        if (response.Objs("segments") is { Count: > 0 } items)
        {
            return items.Where(item => (item.Num("no_speech_prob") ?? 0) < 0.8)
                .Select(item => Turn(item, channel)).OfType<TranscriptionResult.Turn>();
        }
        var text = (response.Str("text") ?? "").Trim();
        var duration = response.Num("duration") ?? 0;
        return text.Length == 0 ? [] : [new TranscriptionResult.Turn(channel, 0, duration, text)];
    }

    private static List<TranscriptionResult.Turn> Coalesced(List<TranscriptionResult.Turn> turns)
    {
        var result = new List<TranscriptionResult.Turn>();
        foreach (var turn in turns)
        {
            if (result.Count > 0 && result[^1] is var last && last.Channel == turn.Channel && last.Speaker == turn.Speaker
                && turn.Start - last.End <= 1.5 && last.Text.CharacterCount() + turn.Text.CharacterCount() < 400)
            {
                result[^1] = last with { End = Math.Max(last.End, turn.End), Text = last.Text + " " + turn.Text };
            }
            else
            {
                result.Add(turn);
            }
        }
        return result;
    }

    private static TranscriptionResult.Turn? Turn(JsonElement item, TranscriptChannel channel)
    {
        var text = (item.Str("text") ?? "").Trim();
        if (text.Length == 0) return null;
        var start = item.Num("start") ?? 0;
        return new TranscriptionResult.Turn(channel, start, item.Num("end") ?? start, text);
    }

    private string ExtractChannel(int index, string file)
    {
        try
        {
            return audio.ExtractChannel(index, file, Settings.Provider == AIProvider.Digisensus ? DigisensusChannelBitrate : OwnServerChannelBitrate);
        }
        catch (TranscriptionError)
        {
            throw;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            throw TranscriptionError.Unsplittable(error.Message);
        }
    }

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    private sealed class MultipartUpload : HttpContent
    {
        private readonly byte[] head;
        private readonly byte[] tail;
        private readonly string file;
        private readonly long fileLength;

        public MultipartUpload(string boundary, IReadOnlyDictionary<string, string> fields, string file)
        {
            var text = new StringBuilder();
            foreach (var (name, value) in fields.OrderBy(field => field.Key, StringComparer.Ordinal))
            {
                text.Append($"--{boundary}\r\nContent-Disposition: form-data; name=\"{name}\"\r\n\r\n{value}\r\n");
            }
            text.Append($"--{boundary}\r\nContent-Disposition: form-data; name=\"file\"; filename=\"audio.{Path.GetExtension(file).TrimStart('.')}\"\r\n");
            text.Append("Content-Type: application/octet-stream\r\n\r\n");
            head = Encoding.UTF8.GetBytes(text.ToString());
            tail = Encoding.UTF8.GetBytes($"\r\n--{boundary}--\r\n");
            this.file = file;
            fileLength = new FileInfo(file).Length;
            Headers.TryAddWithoutValidation("Content-Type", $"multipart/form-data; boundary={boundary}");
        }

        protected override async Task SerializeToStreamAsync(Stream stream, System.Net.TransportContext? context)
        {
            await stream.WriteAsync(head).ConfigureAwait(false);
            await using (var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true))
            {
                await input.CopyToAsync(stream, 1 << 20).ConfigureAwait(false);
            }
            await stream.WriteAsync(tail).ConfigureAwait(false);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = head.Length + fileLength + tail.Length;
            return true;
        }
    }
}
