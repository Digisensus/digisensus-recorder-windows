namespace DigisensusRecorder.Core.Tests;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ActiveLanguageCollection
{
    public const string Name = "Active language";
}

[Collection(ActiveLanguageCollection.Name)]
public sealed class ActiveLanguageTests : IDisposable
{
    public void Dispose() => L.Use(Translations.English);

    [Fact]
    public void EnglishIsSpokenUntilALanguageIsChosen()
    {
        Assert.Equal("en", L.Language);
        Assert.Equal("Stop", L.T("Stop"));
        Assert.Equal("1 call", L.T("{0} calls", 1));
        Assert.Equal("Updated to 1.5.0", L.T("Updated to {0}", "1.5.0"));
    }

    [Fact]
    public void TheChosenLanguageIsSpoken()
    {
        L.Use("lt");
        Assert.Equal("lt", L.Language);
        Assert.Equal(Translations.For("lt").Text("Stop"), L.T("Stop"));
        Assert.Equal("21 skambutis", L.T("{0} calls", 21));
        Assert.Equal("Only on Windows 5", L.T("Only on Windows {0}", 5));

        L.Use("zh-TW");
        Assert.Equal("zh-Hant", L.Language);
        L.Use("pt-PT");
        Assert.Equal("pt-BR", L.Language);
        L.Use("fi-FI");
        Assert.Equal("en", L.Language);
        Assert.Equal("Stop", L.T("Stop"));
    }

    [Fact]
    public void TheLanguageComesFromTheSettingsOrTheSystem()
    {
        var defaults = new InMemorySettingsStore();
        L.Use(new AppLanguageSettings(defaults, new FakeSystemLanguages("lt-LT")));
        Assert.Equal("lt", L.Language);

        L.Use(new AppLanguageSettings(defaults, new FakeSystemLanguages("fi-FI")));
        Assert.Equal("en", L.Language);

        new AppLanguageSettings(defaults, new FakeSystemLanguages("lt-LT")).Apply("ja");
        L.Use(new AppLanguageSettings(defaults, new FakeSystemLanguages("lt-LT")));
        Assert.Equal("ja", L.Language);
        Assert.Equal("3件の通話", L.T("{0} calls", 3));
    }
}
