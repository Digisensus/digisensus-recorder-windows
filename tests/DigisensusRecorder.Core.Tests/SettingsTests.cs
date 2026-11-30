namespace DigisensusRecorder.Core.Tests;

public class SettingsTests
{
    [Fact]
    public void SettingsSurviveInAJsonFile()
    {
        var file = Path.Combine(Path.GetTempPath(), $"dsrec-core-tests-{Guid.NewGuid()}", "settings.json");
        try
        {
            var settings = new JsonFileSettingsStore(file);
            Assert.Null(settings.GetString("aiService"));
            Assert.False(settings.GetBool("onboardingDone"));
            settings.Set("aiService", "own");
            settings.Set("onboardingDone", true);
            settings.Set("messagesNotifiedThrough", 12L);
            settings.Set("messagesRead", [3L, 7L]);
            settings.Set("AppleLanguages", ["lt", "en"]);
            settings.Set("removed", "soon");
            settings.Remove("removed");

            var reopened = new JsonFileSettingsStore(file);
            Assert.Equal("own", reopened.GetString("aiService"));
            Assert.True(reopened.GetBool("onboardingDone"));
            Assert.Equal(true, reopened.GetOptionalBool("onboardingDone"));
            Assert.Null(reopened.GetOptionalBool("shareUsageStatistics"));
            Assert.Equal(12, reopened.GetInteger("messagesNotifiedThrough"));
            Assert.Equal([3, 7], reopened.GetIntegers("messagesRead"));
            Assert.Equal(["lt", "en"], reopened.GetStrings("AppleLanguages"));
            Assert.Null(reopened.Get("removed"));
            Assert.Null(reopened.GetString("onboardingDone"));
            Assert.Null(reopened.GetStrings("aiService"));
            Assert.StartsWith("{\n  \"AppleLanguages\": [", File.ReadAllText(file).ReplaceLineEndings("\n"));

            File.WriteAllText(file, "not json");
            Assert.Null(new JsonFileSettingsStore(file).GetString("aiService"));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(file)!, recursive: true);
        }
    }

    [Fact]
    public void SecretsAreSetReadAndDeleted()
    {
        var secrets = new InMemorySecretStore();
        secrets.Set("digisensus-device-token", "drk_test");
        Assert.Equal("drk_test", secrets.Get("digisensus-device-token"));
        secrets.SetOrDelete("digisensus-device-token", "");
        Assert.Null(secrets.Get("digisensus-device-token"));
        secrets.SetOrDelete("summary-api-key.openai", "sk");
        secrets.Delete("summary-api-key.openai");
        Assert.Null(secrets.Get("summary-api-key.openai"));
    }

    [Fact]
    public void ANewInstallUsesDigisensusAndProcessesAutomatically()
    {
        var settings = new AISettings(new InMemorySettingsStore(), new InMemorySecretStore());
        Assert.Equal(AIService.Digisensus, settings.Service);
        Assert.Equal(new TranscriptionSettings(), settings.Transcription);
        Assert.Equal(new SummarySettings(), settings.Summary);
        Assert.True(settings.AutoTranscribe && settings.AutoSummarize && settings.AutoProcess);
        Assert.Equal(["Digisensus FREE", "Local & Cloud API", "Off"], AIServiceExtensions.AllCases.Select(service => service.Label()));
    }

    [Fact]
    public void SavedServerAddressesAndKeysFromEarlierVersionsAreCarriedOver()
    {
        var defaults = new InMemorySettingsStore();
        var secrets = new InMemorySecretStore();
        defaults.Set("transcriptionProvider", "custom");
        defaults.Set("transcriptionServer", "https://example.com/speech");
        defaults.Set("transcriptionLanguage", "lt");
        defaults.Set("summaryProvider", "custom");
        defaults.Set("summaryServer", "https://api.openai.com");
        defaults.Set("summaryModel", "gpt-6-luna");
        secrets.Set("transcription-api-key", "legacy-key");
        secrets.Set("summary-api-key.openai", "sk-openai");

        var settings = new AISettings(defaults, secrets);
        Assert.Equal(new TranscriptionSettings
        {
            Provider = AIProvider.Custom, Preset = "other", Server = "https://example.com/speech/v1", ApiKey = "legacy-key", Language = "lt",
        }, settings.Transcription);
        Assert.Equal(new SummarySettings
        {
            Provider = AIProvider.Custom, Preset = "openai", Server = "https://api.openai.com/v1", ApiKey = "sk-openai", Model = "gpt-6-luna",
        }, settings.Summary);
        Assert.Equal("https://example.com/speech/v1", defaults.GetString("transcriptionServer"));
        Assert.True(defaults.GetBool("serverAddressesAreAPIRoots"));
        Assert.True(secrets.Get("transcription-api-key") is null && secrets.Get("transcription-api-key.other") == "legacy-key");
    }

    [Fact]
    public void ChoosingServicesSavesThemAndSharesAKeyWithinOneVendor()
    {
        var defaults = new InMemorySettingsStore();
        var secrets = new InMemorySecretStore();
        var settings = new AISettings(defaults, secrets);
        var changes = 0;
        settings.Changed += () => changes++;
        var openAI = Assert.IsType<AIPreset>(AIPreset.Named("openai"));

        settings.Service = AIService.Own;
        Assert.True(settings.Transcription.Provider == AIProvider.Custom && settings.Summary.Provider == AIProvider.Custom);
        Assert.Equal(["own", "custom", "custom"], new[] { "aiService", "transcriptionProvider", "summaryProvider" }.Select(key => defaults.GetString(key)));

        Assert.True(settings.Choose(openAI, AIPurpose.Summary));
        Assert.False(settings.Choose(openAI, AIPurpose.Summary));
        settings.Summary = settings.Summary with { ApiKey = "sk-openai" };
        Assert.Equal("sk-openai", secrets.Get("summary-api-key.openai"));
        Assert.Equal(["openai", "https://api.openai.com/v1", "gpt-6-luna"], new[] { "summaryPreset", "summaryServer", "summaryModel" }.Select(key => defaults.GetString(key)));

        Assert.True(settings.Choose(openAI, AIPurpose.Transcription));
        Assert.True(settings.Transcription.ApiKey == "sk-openai" && settings.Transcription.Model == "whisper-1");
        Assert.Equal("sk-openai", secrets.Get("transcription-api-key.openai"));

        settings.Transcription = settings.Transcription with { ApiKey = "sk-rotated" };
        Assert.Equal("sk-rotated", settings.Summary.ApiKey);
        Assert.Equal("sk-rotated", secrets.Get("summary-api-key.openai"));

        settings.Choose(Assert.IsType<AIPreset>(AIPreset.Named("groq")), AIPurpose.Transcription);
        Assert.Empty(settings.Transcription.ApiKey);
        Assert.Equal("sk-rotated", settings.Summary.ApiKey);
        settings.Choose(openAI, AIPurpose.Transcription);
        Assert.Equal("sk-rotated", settings.Transcription.ApiKey);

        settings.Summary = settings.Summary with { ApiKey = "" };
        Assert.True(secrets.Get("summary-api-key.openai") is null && settings.Transcription.ApiKey.Length == 0);

        settings.AutoProcess = false;
        settings.Service = AIService.Off;
        Assert.True(changes > 8);
        var reloaded = new AISettings(defaults, secrets);
        Assert.Equal(AIService.Off, reloaded.Service);
        Assert.Equal(settings.Transcription, reloaded.Transcription);
        Assert.Equal(settings.Summary, reloaded.Summary);
        Assert.False(reloaded.AutoTranscribe || reloaded.AutoSummarize);
    }

    [Fact]
    public void TheLogRollsOverWhenItGrowsLarge()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"dsrec-core-tests-{Guid.NewGuid()}");
        try
        {
            var file = Path.Combine(folder, FileLog.FileName);
            var time = new ImpatientTime(new DateTimeOffset(2026, 11, 6, 12, 51, 50, TimeSpan.Zero));
            var log = new FileLog(file, time);
            log.Write("first");
            log.Write("second");
            Assert.Equal("2026-11-06T12:51:50Z first\n2026-11-06T12:51:50Z second\n", File.ReadAllText(file));

            File.WriteAllText(file, new string('x', 2_000_001));
            new FileLog(file, time).Write("after");
            Assert.Equal("2026-11-06T12:51:50Z after\n", File.ReadAllText(file));
            Assert.Equal(2_000_001, new FileInfo(Path.Combine(folder, "Digisensus Recorder.old.log")).Length);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
