using System.Text;

namespace DigisensusRecorder.Core.Tests;

[Collection(ActiveLanguageCollection.Name)]
public sealed class PlatformStringsTests : IDisposable
{
    private static readonly Dictionary<string, string> Written = new(StringComparer.Ordinal)
    {
        ["en"] = """{"Stop": "Halt", "{0} calls": {"one": "{0} ring", "other": "{0} rings"}, "Only here": "Only on this platform"}""",
        ["lt"] = """{"Stop": "Stabdyti čia", "Only here": "Tik čia"}""",
    };

    public PlatformStringsTests() => L.UsePlatformStrings(Strings);

    public void Dispose()
    {
        L.UsePlatformStrings(null);
        L.Use(Translations.English);
    }

    private static Stream? Strings(string code) =>
        Written.TryGetValue(code, out var text) ? new MemoryStream(Encoding.UTF8.GetBytes(text)) : null;

    [Fact]
    public void PlatformStringsReplaceTheSharedOnes()
    {
        Assert.Equal("Halt", L.T("Stop"));
        Assert.Equal("1 ring", L.T("{0} calls", 1));
        Assert.Equal("4 rings", L.T("{0} calls", 4));
        Assert.Equal("Only on this platform", L.T("Only here"));

        L.Use("lt");
        Assert.Equal("Stabdyti čia", L.T("Stop"));
        Assert.Equal("Tik čia", L.T("Only here"));
        Assert.Equal("21 skambutis", L.T("{0} calls", 21));
    }

    [Fact]
    public void EverythingElseIsLookedUpAsBefore()
    {
        Assert.Equal("Record", L.T("Record"));
        Assert.Equal("Updated to 1.5.0", L.T("Updated to {0}", "1.5.0"));

        L.Use("de");
        Assert.NotEqual("Halt", L.T("Stop"));
        Assert.Equal("Only on this platform", L.T("Only here"));
        Assert.NotEqual("No calls yet", L.T("No calls yet"));

        L.Use("fi-FI");
        Assert.Equal("Halt", L.T("Stop"));
    }

    [Fact]
    public void TheSharedStringsComeBackWhenThePlatformStringsAreTakenAway()
    {
        L.Use("lt");
        var replaced = L.T("Stop");

        L.UsePlatformStrings(null);

        Assert.Equal("lt", L.Language);
        Assert.NotEqual(replaced, L.T("Stop"));
        Assert.Equal("Only here", L.T("Only here"));
        L.Use(Translations.English);
        Assert.Equal("Stop", L.T("Stop"));
        Assert.Equal("1 call", L.T("{0} calls", 1));
    }
}
