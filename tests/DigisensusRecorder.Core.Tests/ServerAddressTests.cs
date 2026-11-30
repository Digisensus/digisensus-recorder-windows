namespace DigisensusRecorder.Core.Tests;

public class ServerAddressTests
{
    [Fact]
    public void VersionInTheServerAddressIsNotRepeated()
    {
        foreach (var server in new[] { "https://api.openai.com/v1", "https://api.openai.com/v1/", " https://api.openai.com/v1\n" })
        {
            Assert.Equal("https://api.openai.com/v1/audio/transcriptions", ServerAddress.Endpoint("v1/audio/transcriptions", server)?.AbsoluteUri);
            Assert.Equal("https://api.openai.com/v1/chat/completions", ServerAddress.Endpoint("v1/chat/completions", server)?.AbsoluteUri);
        }
    }

    [Fact]
    public void ServerAddressWithoutVersionGetsIt()
    {
        Assert.Equal("https://api.openai.com/v1/models", ServerAddress.Endpoint("v1/models", "https://api.openai.com")?.AbsoluteUri);
        Assert.Equal("http://localhost:8000/v1/models", ServerAddress.Endpoint("v1/models", "http://localhost:8000/")?.AbsoluteUri);
        Assert.Equal("http://localhost:8000/health", ServerAddress.Endpoint("health", "http://localhost:8000")?.AbsoluteUri);
    }

    [Fact]
    public void ServerAddressWithAPathIsTheAPIRoot()
    {
        Assert.Equal("https://example.com/openai/v1/models", ServerAddress.Endpoint("v1/models", "https://example.com/openai/v1")?.AbsoluteUri);
        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/openai/chat/completions",
            ServerAddress.Endpoint("v1/chat/completions", "https://generativelanguage.googleapis.com/v1beta/openai")?.AbsoluteUri);
    }

    [Fact]
    public void SavedAddressWithAPathKeepsCallingTheSameEndpoints()
    {
        Assert.Equal("https://example.com/speech/v1", ServerAddress.ApiRoot("https://example.com/speech"));
        Assert.Equal("https://example.com/speech/v1", ServerAddress.ApiRoot("https://example.com/speech/"));
        Assert.Equal("http://localhost:8000", ServerAddress.ApiRoot("http://localhost:8000"));
        Assert.Equal("http://localhost:8000/", ServerAddress.ApiRoot("http://localhost:8000/"));
        Assert.Equal("https://api.openai.com/v1", ServerAddress.ApiRoot("https://api.openai.com/v1"));
        Assert.Equal("https://example.com/speech/v1/audio/transcriptions",
            ServerAddress.Endpoint("v1/audio/transcriptions", ServerAddress.ApiRoot("https://example.com/speech"))?.AbsoluteUri);
    }

    [Fact]
    public void HealthIsCheckedAtTheServerRootFirst()
    {
        Assert.Equal(["http://localhost:8000/health", "http://localhost:8000/v1/health"],
            ServerAddress.HealthChecks("http://localhost:8000/v1").Select(url => url.AbsoluteUri));
        Assert.Equal(["http://localhost:8000/health"], ServerAddress.HealthChecks("http://localhost:8000").Select(url => url.AbsoluteUri));
        Assert.Empty(ServerAddress.HealthChecks("localhost:8000"));
    }

    [Fact]
    public void AddressWithoutSchemeIsRejected()
    {
        Assert.Null(ServerAddress.Endpoint("v1/models", "api.openai.com/v1"));
        Assert.Null(ServerAddress.Endpoint("v1/models", "localhost:8000"));
        Assert.Null(ServerAddress.Endpoint("v1/models", ""));
    }

    [Fact]
    public void SavedServerAddressesFindTheirPreset()
    {
        Assert.Equal("openai", AIPreset.Matching("https://api.openai.com", AIPurpose.Transcription).Id);
        Assert.Equal("openai", AIPreset.Matching("https://api.openai.com/v1/", AIPurpose.Summary).Id);
        Assert.Equal(AIPreset.Local, AIPreset.Matching("http://localhost:8000", AIPurpose.Transcription));
        Assert.Equal("ollama", AIPreset.Matching("http://localhost:11434", AIPurpose.Summary).Id);
        Assert.Equal(AIPreset.Local, AIPreset.Matching("http://localhost:11434", AIPurpose.Transcription));
        Assert.Equal(AIPreset.Other, AIPreset.Matching("https://whisper.example.com/v1", AIPurpose.Transcription));
    }

    [Fact]
    public void EveryFixedPresetHasAValidAddress()
    {
        foreach (var preset in AIPreset.All)
        {
            if (preset.Server is { } server) Assert.NotNull(ServerAddress.Endpoint("v1/models", server));
        }
        Assert.Equal(AIPreset.All.Count, AIPreset.All.Select(preset => preset.Id).Distinct().Count());
    }

    [Fact]
    public void ModelListsKeepWhatFitsThePurpose()
    {
        string[] openAI =
        [
            "gpt-5-mini", "whisper-1", "gpt-4o-transcribe", "gpt-4o-mini-tts", "text-embedding-3-small",
            "dall-e-3", "omni-moderation-latest", "gpt-realtime", "gpt-4.1",
        ];
        Assert.Equal(["whisper-1"], ModelList.Offered(openAI, AIPurpose.Transcription));
        Assert.Equal(["gpt-4.1", "gpt-5-mini"], ModelList.Offered(openAI, AIPurpose.Summary));
        Assert.Equal(["llama3.2", "qwen3:8b"], ModelList.Offered(["llama3.2", "qwen3:8b"], AIPurpose.Transcription));
    }

    [Fact]
    public void ConnectionMessageListsAtMostAFewModels()
    {
        var names = Enumerable.Range(1, 30).Select(number => $"model-{number}").ToList();
        var message = ConnectionCheck.Describe(names, "qwen", AIPurpose.Summary);
        Assert.StartsWith("Connected, but it has no model “qwen”. It offers: model-1, model-2,", message);
        Assert.EndsWith(", ….", message);
    }

    [Fact]
    public void AutomaticSummaryModelSkipsEmbeddingAndSpeechModels()
    {
        Assert.Equal("llama3.2", ModelList.LikelyChatModel(["BAAI/bge-m3", "nomic-embed-text", "whisper-1", "llama3.2"]));
        Assert.Equal("meta-llama/Llama-3.3-70B-Instruct-Turbo",
            ModelList.LikelyChatModel(["Qwen/Qwen3-8B", "meta-llama/Llama-3.3-70B-Instruct-Turbo"]));
        Assert.Null(ModelList.LikelyChatModel(["text-embedding-3-small"]));
    }

    [Fact]
    public void ConnectionWithoutAChosenModelIsNotReportedAsReady()
    {
        var message = ConnectionCheck.Describe(["llama3.2"], "", AIPurpose.Summary);
        Assert.StartsWith("Connected, but no model is chosen.", message);
    }

    [Fact]
    public void ChoosingAServiceFillsItsAddressAndModelAndSharesTheKeyOnlyWithTheSameService()
    {
        var openAI = Assert.IsType<AIPreset>(AIPreset.Named("openai"));
        var summary = new SummarySettings().Using(openAI, new TranscriptionSettings()) with { ApiKey = "sk-openai" };
        Assert.True(summary.Server == "https://api.openai.com/v1" && summary.Model == "gpt-6-luna");

        var transcription = (new TranscriptionSettings() with { ApiKey = "local-key" }).Using(openAI, summary);
        Assert.True(transcription.ApiKey == "sk-openai" && transcription.Model == "whisper-1");
        Assert.True(transcription.SharesService(summary));

        transcription = transcription.Using(Assert.IsType<AIPreset>(AIPreset.Named("groq")), summary);
        Assert.Empty(transcription.ApiKey);
        Assert.Equal("https://api.groq.com/openai/v1", transcription.Server);

        transcription = transcription.Using(AIPreset.Local, summary);
        Assert.True(transcription.Server == TranscriptionSettings.DefaultServer && transcription.ApiKey.Length == 0);
        summary = summary.Using(AIPreset.Other, transcription);
        Assert.True(summary.Server.Length == 0 && summary.Model.Length == 0);
        Assert.False(summary.SharesService(transcription));
    }

    [Fact]
    public void OnboardingOffersOnlyServicesThatDoBoth()
    {
        var both = AIPreset.All.Where(preset => preset.Serves(AIPurpose.Transcription) && preset.Serves(AIPurpose.Summary)).Select(preset => preset.Id);
        Assert.Equal(["local", "openai", "mistral", "groq", "together", "other"], both);
    }

    [Fact]
    public void KeysOverPlainHttpAndCredentialsInAddressesAreNoticed()
    {
        var remote = new SummarySettings { Provider = AIProvider.Custom, Server = "http://speech.example.com/v1", ApiKey = "sk" };
        Assert.True(ServerAddress.SendsKeyInTheClear(remote));
        Assert.False(ServerAddress.SendsKeyInTheClear(remote with { ApiKey = "" }));
        Assert.False(ServerAddress.SendsKeyInTheClear(remote with { Server = "https://speech.example.com/v1" }));
        Assert.False(ServerAddress.SendsKeyInTheClear(remote with { Server = "http://localhost:9000/v1" }));
        Assert.False(ServerAddress.SendsKeyInTheClear(remote with { Server = "http://[::1]:9000/v1" }));
        Assert.Equal("https://example.com/v1?x=1", ServerAddress.WithoutCredentials("https://user:pw@example.com/v1?x=1"));
        Assert.Equal(" https://example.com/v1", ServerAddress.WithoutCredentials(" https://example.com/v1"));
        Assert.Equal("https://example.com/a@b", ServerAddress.WithoutCredentials("https://example.com/a@b"));
        Assert.NotNull(ServerAddress.Web("https://recorder.digisensus.com/referral-terms"));
        Assert.Null(ServerAddress.Web("javascript:alert(1)"));
        Assert.Equal([AIPreset.Local.Id, "ollama", "lmstudio"],
            AIPreset.Choices([AIPurpose.Summary], AIPresetPlace.ThisComputer).Select(preset => preset.Id));
    }
}
