using System.Text;
using System.Text.Json;

namespace DigisensusRecorder.Core.Tests;

public class OwnServiceTests : IDisposable
{
    private const string SummaryAnswer = """{"choices":[{"message":{"content":"{\"headline\":\"Short call.\",\"summary\":\"Short call.\"}"}}]}""";

    private readonly World world = new();

    private readonly TranscriptSegment[] transcript =
        [new() { Id = null, RecordingId = 1, Channel = TranscriptChannel.Me, StartTime = 0, EndTime = 2, Text = "Labas" }];

    public void Dispose() => world.Dispose();

    private SummaryClient SummaryClient(AIPreset preset, string server, string apiKey = "") =>
        world.SummaryClient(new SummarySettings
        {
            ApiKey = apiKey, Provider = AIProvider.Custom, Preset = preset.Id, Server = server, Model = "gpt-6-luna",
        });

    private static AIPreset Preset(string id) => Assert.IsType<AIPreset>(AIPreset.Named(id));

    private static string StereoRecording()
    {
        var file = Path.Combine(Path.GetTempPath(), $"own-{Guid.NewGuid()}.ogg");
        File.WriteAllText(file, "OggS");
        return file;
    }

    [Fact]
    public async Task CloudSummaryRetriesWithoutTuningWhenTheModelRefusesIt()
    {
        world.Network.Enqueue(400, """{"error":{"message":"Unsupported parameter: 'max_tokens' is not supported with this model."}}""");
        world.Network.Enqueue(200, SummaryAnswer);
        var summary = await SummaryClient(Preset("openai"), "https://api.openai.com/v1").SummarizeAsync(transcript);
        Assert.Equal("Short call.", summary.Headline);
        var bodies = world.Network.SentBodies;
        Assert.Equal(2, bodies.Count);
        Assert.True(bodies[0].Int("max_tokens") == 3000 && bodies[0].Member("chat_template_kwargs") is null);
        Assert.True(bodies[1].Member("max_tokens") is null && bodies[1].Member("temperature") is null);
        Assert.All(world.Network.Requests, request => Assert.Equal("https://api.openai.com/v1/chat/completions", request.Url.AbsoluteUri));
    }

    [Fact]
    public async Task DigisensusSummaryCarriesOnlyTheModelAndTheConversation()
    {
        world.Network.Enqueue(200, SummaryAnswer);
        await world.SummaryClient(new SummarySettings { Server = "https://recorder.example/v1" }).SummarizeAsync(transcript);
        var body = Assert.Single(world.Network.SentBodies);
        Assert.Equal(["messages", "model"], body.EnumerateObject().Select(member => member.Name).Order());
    }

    [Fact]
    public async Task LocalSummaryFirstAsksToSkipThinking()
    {
        world.Network.Enqueue(400, "{}");
        world.Network.Enqueue(400, "{}");
        world.Network.Enqueue(400, """{"error":{"message":"bad request"}}""");
        await Assert.ThrowsAsync<SummaryError>(() => SummaryClient(AIPreset.Local, "http://localhost:9000").SummarizeAsync(transcript));
        var bodies = world.Network.SentBodies;
        Assert.Equal(3, bodies.Count);
        Assert.NotNull(bodies[0].Member("chat_template_kwargs"));
        Assert.True(bodies[1].Member("chat_template_kwargs") is null && bodies[1].Int("max_tokens") == 3000);
        Assert.Null(bodies[2].Member("max_tokens"));
    }

    [Fact]
    public async Task AnthropicSummaryUsesTheMessagesAPI()
    {
        world.Network.Enqueue(200, """
            {"type":"message","stop_reason":"end_turn","content":[{"type":"thinking","thinking":""},
            {"type":"text","text":"{\"headline\":\"Short call.\",\"summary\":\"Short call.\"}"}]}
            """);
        var summary = await SummaryClient(Preset("anthropic"), "https://api.anthropic.com/v1", apiKey: "sk-test").SummarizeAsync(transcript);

        Assert.Equal("Short call.", summary.Headline);
        var request = world.Network.Requests[0];
        Assert.Equal("https://api.anthropic.com/v1/messages", request.Url.AbsoluteUri);
        Assert.Equal("sk-test", request.Header("x-api-key"));
        Assert.Equal("2023-06-01", request.Header("anthropic-version"));
        Assert.Null(request.Header("Authorization"));
        var body = world.Network.SentBodies[0];
        Assert.NotNull(body.Str("system"));
        Assert.Equal(["user"], body.Objs("messages")?.Select(message => message.Str("role")));
        Assert.True(body.Int("max_tokens") == 16000 && body.Member("temperature") is null);
        Assert.Equal("low", body.Obj("output_config")?.Str("effort"));
    }

    [Fact]
    public async Task AnthropicSummaryRetriesWithoutEffortForOlderModels()
    {
        world.Network.Enqueue(400, """{"type":"error","error":{"type":"invalid_request_error","message":"effort is not supported"}}""");
        world.Network.Enqueue(200, """{"stop_reason":"end_turn","content":[{"type":"text","text":"{\"headline\":\"Short call.\"}"}]}""");
        var summary = await SummaryClient(Preset("anthropic"), "https://api.anthropic.com/v1").SummarizeAsync(transcript);
        Assert.Equal("Short call.", summary.Headline);
        Assert.Equal([false, true], world.Network.SentBodies.Select(body => body.Member("output_config") is null));
    }

    [Fact]
    public async Task AnthropicRefusalIsReportedAsDeclined()
    {
        world.Network.Enqueue(200, """{"stop_reason":"refusal","content":[]}""");
        var error = await Assert.ThrowsAsync<SummaryError>(() =>
            SummaryClient(Preset("anthropic"), "https://api.anthropic.com/v1").SummarizeAsync(transcript));
        Assert.Equal(SummaryError.Kind.Declined, error.Reason);
        Assert.Single(world.Network.Requests);
    }

    [Fact]
    public async Task AnthropicModelListAsksForAllModelsWithItsOwnHeaders()
    {
        var settings = new SummarySettings
        {
            Provider = AIProvider.Custom, Preset = "anthropic", Server = "https://api.anthropic.com/v1", ApiKey = "sk-test",
        };
        world.Network.Enqueue(200, """{"data":[{"id":"claude-haiku-5-5","type":"model"}],"has_more":false}""");
        var listed = await ModelList.FetchAsync(settings, AIPurpose.Summary, world.Http, world.AppVersion);

        Assert.Equal(["claude-haiku-5-5"], listed.Names);
        var request = world.Network.Requests[0];
        Assert.Equal("https://api.anthropic.com/v1/models?limit=1000", request.Url.AbsoluteUri);
        Assert.True(request.Header("x-api-key") == "sk-test" && request.Header("Authorization") is null);
    }

    [Fact]
    public void AnthropicPresetIsIgnoredWhileSignedInToDigisensus()
    {
        var settings = new SummarySettings { Preset = "anthropic" };
        Assert.Equal(AIPresetAPI.OpenAICompatible, settings.Api(AIPurpose.Summary));
        Assert.Equal(AIPresetAPI.Anthropic, (settings with { Provider = AIProvider.Custom }).Api(AIPurpose.Summary));
    }

    [Fact]
    public async Task OwnServerTranscribesEachChannelWithoutTheAgentChannelField()
    {
        var file = StereoRecording();
        try
        {
            var settings = new TranscriptionSettings { Provider = AIProvider.Custom, Preset = "openai", Server = "https://api.openai.com/v1" };
            world.Network.Enqueue(200, """{"text":"Hello","language":"english","duration":1,"segments":[{"start":0,"end":1,"text":"Hello"}]}""");
            world.Network.Enqueue(200, """{"text":"Labas","language":"lithuanian","duration":1,"segments":[{"start":0.5,"end":1,"text":"Labas"}]}""");
            var result = await world.TranscriptionClient(settings).TranscribeAsync(file);

            Assert.Equal(2, world.Network.Requests.Count);
            foreach (var request in world.Network.Requests)
            {
                Assert.Equal("https://api.openai.com/v1/audio/transcriptions", request.Url.AbsoluteUri);
                Assert.DoesNotContain("agent_channel", Encoding.UTF8.GetString(request.Body));
            }
            Assert.Equal([TranscriptChannel.Them, TranscriptChannel.Me], result.Turns.Select(turn => turn.Channel));
            Assert.Equal("english", result.Language);
            Assert.Equal(2, world.Audio.Extracted.Count);
            Assert.All(world.Audio.Extracted, mono => Assert.False(File.Exists(mono)));
            Assert.Equal(["channel 0", "channel 1"], world.Network.Requests.Select(request =>
                Encoding.UTF8.GetString(request.Body).Split("application/octet-stream\r\n\r\n")[1].Split("\r\n--")[0]));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task DigisensusGetsNoServiceSwitchesFromTheApp()
    {
        var file = StereoRecording();
        try
        {
            world.Network.Enqueue(200, """{"text":"","language":"lt","duration":1,"dialogue":[{"speaker":"speaker_0","start":0,"end":1,"text":"Labas"}]}""");
            var result = await world.TranscriptionClient(new TranscriptionSettings { Server = "https://recorder.example/v1" }).TranscribeAsync(file);

            var body = Encoding.UTF8.GetString(world.Network.Requests[0].Body);
            Assert.True(!body.Contains("diarize") && !body.Contains("agent_channel"));
            Assert.Equal([0], result.Turns.Select(turn => turn.Speaker));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task TheUploadIsTheSameMultipartBodyTheMacAppSends()
    {
        var file = StereoRecording();
        try
        {
            var settings = new TranscriptionSettings
            {
                Provider = AIProvider.Custom, Preset = "other", Server = "https://speech.example/v1", ApiKey = "key", Model = "whisper-1", Language = "lt",
            };
            world.Network.Enqueue(200, """{"segments":[{"speaker":"agent","start":0,"end":1,"text":"Labas"}]}""");
            world.Network.Enqueue(200, """{"text":"x"}""");
            await world.TranscriptionClient(settings).TranscribeAsync(file);
            var request = world.Network.Requests[0];
            var contentType = Assert.IsType<string>(request.Header("Content-Type"));
            Assert.StartsWith("multipart/form-data; boundary=digisensus-recorder-", contentType);
            var boundary = contentType["multipart/form-data; boundary=".Length..];
            Assert.Equal(
                $"--{boundary}\r\nContent-Disposition: form-data; name=\"language\"\r\n\r\nlt\r\n"
                + $"--{boundary}\r\nContent-Disposition: form-data; name=\"model\"\r\n\r\nwhisper-1\r\n"
                + $"--{boundary}\r\nContent-Disposition: form-data; name=\"response_format\"\r\n\r\nverbose_json\r\n"
                + $"--{boundary}\r\nContent-Disposition: form-data; name=\"timestamp_granularities[]\"\r\n\r\nsegment\r\n"
                + $"--{boundary}\r\nContent-Disposition: form-data; name=\"file\"; filename=\"audio.ogg\"\r\n"
                + "Content-Type: application/octet-stream\r\n\r\nchannel 0"
                + $"\r\n--{boundary}--\r\n",
                Encoding.UTF8.GetString(request.Body));
            Assert.Equal(request.Body.Length.ToString(), request.Header("Content-Length"));
            Assert.Equal("Bearer key", request.Header("Authorization"));
            Assert.Null(request.Header("X-App-Build"));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task TheSummaryRequestCarriesTheTranscriptTheTagsAndTheCallDate()
    {
        world.Network.Enqueue(200, SummaryAnswer);
        var recordedAt = Assert.NotNull(Agreement.Date("2026-10-24"));
        TranscriptSegment[] segments =
        [
            new() { RecordingId = 1, Channel = TranscriptChannel.Them, StartTime = 65.9, EndTime = 70, Text = "Labas" },
            new() { RecordingId = 1, Channel = TranscriptChannel.Me, StartTime = 3725, EndTime = 3730, Text = "Ačiū / iki" },
        ];
        await world.SummaryClient(new SummarySettings { Server = "https://recorder.example", ApiKey = "drk_test", Model = "chat-lt" })
            .SummarizeAsync(segments, knownTags: ["Work", "Clients"], recordedAt: recordedAt, languageRule: SummaryLanguage.Rule("lt"));
        var request = world.Network.Requests[0];
        Assert.Equal("https://recorder.example/v1/chat/completions", request.Url.AbsoluteUri);
        Assert.True(request.Header("Authorization") == "Bearer drk_test" && request.Header("Content-Type") == "application/json");
        Assert.True(request.Header("X-App-Build") == "115" && request.Header("X-App-Distribution") == "direct");
        Assert.Equal(world.AppVersion.DeviceID, request.Header("X-Device-ID"));
        var messages = Assert.IsAssignableFrom<IReadOnlyList<JsonElement>>(world.Network.SentBodies[0].Objs("messages"));
        Assert.Equal("Transcript:\n[1:05] Them: Labas\n[62:05] Me: Ačiū / iki", messages[1].Str("content"));
        var system = Assert.IsType<string>(messages[0].Str("content"));
        Assert.StartsWith(Core.SummaryClient.Instructions + "\nWrite every text value in Lithuanian, whatever language the call is in. Keep the JSON keys", system);
        Assert.Contains("\nTags already in use (reuse one when it fits): Work, Clients.\nThe call was recorded on Saturday 2026-10-24 at 00:00. The days after it: Sun 2026-10-25,", system);
        Assert.Contains("Ačiū \\/ iki", Encoding.UTF8.GetString(request.Body));
    }

    [Fact]
    public async Task ACutOffAnswerIsTriedAgainAndRefusalsAreExplainedByTheServer()
    {
        world.Network.Enqueue(200, """{"choices":[{"finish_reason":"length","message":{"content":"{\"headline\":\"Sho"}}]}""");
        world.Network.Enqueue(200, SummaryAnswer);
        var summary = await SummaryClient(Preset("openai"), "https://api.openai.com/v1").SummarizeAsync(transcript);
        Assert.Equal("Short call.", summary.Headline);

        world.Network.Forget();
        var updates = 0;
        world.AppVersion.UpdateRequired += () => updates++;
        world.Network.Enqueue(426, """{"error":{"code":"update_required","message":"Update Digisensus Recorder to keep using the service."}}""");
        var refused = await Assert.ThrowsAsync<SummaryError>(() =>
            world.SummaryClient(new SummarySettings { Server = "https://recorder.example" }).SummarizeAsync(transcript));
        Assert.Equal("Update Digisensus Recorder to keep using the service.", refused.Message);
        Assert.Equal(1, updates);

        world.Network.Enqueue(503, "<html>down</html>");
        var failed = await Assert.ThrowsAsync<SummaryError>(() =>
            world.SummaryClient(new SummarySettings { Server = "https://recorder.example" }).SummarizeAsync(transcript));
        Assert.Equal("The summary server answered 503: <html>down</html>", failed.Message);
        var invalid = await Assert.ThrowsAsync<SummaryError>(() =>
            world.SummaryClient(new SummarySettings { Server = "recorder.example" }).SummarizeAsync(transcript));
        Assert.Equal(SummaryError.Kind.BadServerURL, invalid.Reason);
    }
}
