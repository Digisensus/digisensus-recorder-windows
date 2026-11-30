namespace DigisensusRecorder.Core.Tests;

public class TranscriptionJobTests : IDisposable
{
    private readonly World world = new();

    public void Dispose() => world.Dispose();

    private TranscriptionClient Client(string server = "https://recorder.example", AIProvider provider = AIProvider.Digisensus) =>
        world.TranscriptionClient(new TranscriptionSettings { Provider = provider, Server = server, ApiKey = "drk_test" });

    private void Answer(int status, string json, Dictionary<string, string>? headers = null) =>
        world.Network.AlwaysAnswer(status, json, headers);

    [Fact]
    public void PollScheduleIsTenThenThirtyThenSixtySecondsForTwoHours()
    {
        Assert.Equal(10, TranscriptionClient.PollDelay(0));
        Assert.Equal(10, TranscriptionClient.PollDelay(99));
        Assert.Equal(30, TranscriptionClient.PollDelay(100));
        Assert.Equal(30, TranscriptionClient.PollDelay(199));
        Assert.Equal(60, TranscriptionClient.PollDelay(200));
        Assert.Equal(60, TranscriptionClient.PollDelay(249));
        Assert.Null(TranscriptionClient.PollDelay(250));
        var total = Enumerable.Range(0, 250).Sum(polls => TranscriptionClient.PollDelay(polls) ?? 0);
        Assert.Equal(7000, total);
    }

    [Fact]
    public async Task PollReadsRunningDoneFailedAndThrottled()
    {
        var client = Client();
        Answer(202, """{"id":"j1","status":"running","poll_interval":10}""");
        var running = Assert.IsType<TranscriptionClient.Poll.Running>(await client.PollAsync("j1"));
        Assert.Equal(10, running.WaitHint);

        Answer(200, """{"text":"labas","language":"lt","duration":90,"dialogue":[{"speaker":"agent","start":0,"end":90,"text":"labas"}]}""");
        var done = Assert.IsType<TranscriptionClient.Poll.Done>(await client.PollAsync("j1"));
        Assert.Equal("labas", done.Json.Str("text"));
        var result = await client.FinishAsync(done.Json, "/dev/null", (_, _) =>
        {
            Assert.Fail("the server labelled speakers: no channel split expected");
            return Task.FromResult(JsonRead.EmptyObject);
        });
        Assert.True(result.Turns.Count == 1 && result.Turns[0].Channel == TranscriptChannel.Me && result.Language == "lt");

        Answer(200, """{"id":"j1","status":"failed","error":{"code":"transcription_failed","message":"Transcription failed. Please try again."}}""");
        var failed = Assert.IsType<TranscriptionClient.Poll.Failed>(await client.PollAsync("j1"));
        Assert.Equal("Transcription failed. Please try again.", failed.Message);

        Answer(429, """{"error":{"code":"rate_limited","message":"Polling too often."}}""", new() { ["Retry-After"] = "15" });
        var throttled = Assert.IsType<TranscriptionClient.Poll.Running>(await client.PollAsync("j1"));
        Assert.Equal(15, throttled.WaitHint);

        Answer(404, """{"error":{"code":"job_not_found","message":"No such transcription job."}}""");
        Assert.IsType<TranscriptionClient.Poll.Failed>(await client.PollAsync("j1"));

        Answer(401, """{"error":{"code":"invalid_api_key","message":"Not signed in."}}""");
        await Assert.ThrowsAsync<TranscriptionError>(() => client.PollAsync("j1"));

        var last = world.Network.Requests[^1];
        Assert.Equal("/v1/audio/transcriptions/jobs/j1", last.Url.AbsolutePath);
        Assert.Equal("Bearer drk_test", last.Header("Authorization"));
    }

    [Fact]
    public async Task SubmitPostsTheRecordingAndReadsTheJob()
    {
        var client = Client();
        var file = Path.Combine(Path.GetTempPath(), $"job-{Guid.NewGuid()}.ogg");
        File.WriteAllText(file, "OggS");
        try
        {
            Answer(202, """{"id":"abc","status":"running","poll_interval":10,"audio_seconds":90}""");
            var job = await client.SubmitAsync(file);
            Assert.Equal(new TranscriptionClient.Job("abc"), job);
            var request = world.Network.Requests[^1];
            Assert.True(request.Method == HttpMethod.Post && request.Url.AbsolutePath == "/v1/audio/transcriptions/jobs");

            Answer(402, """{"error":{"code":"insufficient_credits","message":"Today's free Digisensus credit is used up."}}""");
            var refused = await Assert.ThrowsAsync<TranscriptionError>(() => client.SubmitAsync(file));
            Assert.Equal("Today's free Digisensus credit is used up.", refused.Message);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task ConnectionCheckReachesModelsUnderAServerAddressEndingInV1()
    {
        var client = Client(server: "https://api.openai.com/v1", provider: AIProvider.Custom);
        Answer(401, """{"error":{"message":"Incorrect API key provided."}}""");
        Assert.Equal("https://api.openai.com/v1 refused the API key.", await client.CheckConnectionAsync());
        Assert.Equal("https://api.openai.com/v1/models", world.Network.Requests[^1].Url.AbsoluteUri);

        Answer(200, """{"object":"list","data":[{"id":"whisper-1"}]}""");
        Assert.Equal("Connected; model “whisper-1” is available.", await client.CheckConnectionAsync());
    }

    [Fact]
    public async Task PollKeepsWaitingOnServerTroubleAndExplainsOtherAnswers()
    {
        var client = Client();
        Answer(503, "busy");
        Assert.Null(Assert.IsType<TranscriptionClient.Poll.Running>(await client.PollAsync("j1")).WaitHint);
        Assert.Contains("job j1 poll answered 503, trying again", world.Log.Lines);
        Answer(200, "not json");
        Assert.IsType<TranscriptionClient.Poll.Running>(await client.PollAsync("j1"));
        Answer(429, "{}");
        Assert.Equal(15, Assert.IsType<TranscriptionClient.Poll.Running>(await client.PollAsync("j1")).WaitHint);
        Answer(400, "plain words");
        var error = await Assert.ThrowsAsync<TranscriptionError>(() => client.PollAsync("j1"));
        Assert.Equal("The transcription server answered 400: plain words", error.Message);
        await Assert.ThrowsAsync<TranscriptionError>(() => Client(server: "nowhere").PollAsync("j1"));

        world.Network.Forget();
        await client.CancelAsync("j1");
        var cancelled = Assert.Single(world.Network.Requests);
        Assert.True(cancelled.Method == HttpMethod.Delete && cancelled.Url.AbsolutePath == "/v1/audio/transcriptions/jobs/j1");
        Assert.Equal("115", cancelled.Header("X-App-Build"));
    }

    [Fact]
    public async Task ASplitRecordingWaitsForEachChannelJob()
    {
        var file = Path.Combine(Path.GetTempPath(), $"job-{Guid.NewGuid()}.ogg");
        File.WriteAllText(file, "OggS");
        try
        {
            var client = Client();
            world.Network.Enqueue(202, """{"id":"a","poll_interval":45}""");
            world.Network.Enqueue(202, """{"poll_interval":45}""");
            world.Network.Enqueue(200, """{"text":"Hello","duration":2,"language":"en"}""");
            world.Network.Enqueue(202, """{"id":"b"}""");
            world.Network.Enqueue(200, """{"status":"failed","error":{"message":"No speech."}}""");
            var error = await Assert.ThrowsAsync<TranscriptionError>(() =>
                client.FinishAsync(JsonRead.EmptyObject, file, client.SubmitAndWaitAsync));
            Assert.True(error.Status == 200 && error.Message == "The transcription server answered 200: No speech." && error.Detail == "No speech.");
            Assert.Equal([10, 45, 10], world.Time.Waits.Select(wait => wait.TotalSeconds));
            Assert.All(world.Audio.Extracted, mono => Assert.False(File.Exists(mono)));

            var missing = await Assert.ThrowsAsync<TranscriptionError>(() =>
                client.FinishAsync(JsonRead.EmptyObject, file + ".gone", client.SubmitAndWaitAsync));
            Assert.Equal(TranscriptionError.Kind.Unsplittable, missing.Reason);
            Assert.StartsWith("This server doesn't separate speakers, and the recording's channels couldn't be split: ", missing.Message);
        }
        finally
        {
            File.Delete(file);
        }
    }
}
