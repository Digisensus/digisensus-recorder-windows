using System.Globalization;

namespace DigisensusRecorder.Core.Tests;

public class LanguagesTests
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en");

    [Fact]
    public void HundredLanguagesEachListedOnce()
    {
        Assert.Equal(100, Languages.Codes.Count);
        Assert.Equal(100, Languages.Codes.Distinct().Count());
        Assert.Equal(100, Languages.English.Select(language => language.Name).Distinct().Count());
        Assert.Equal("Lithuanian", Languages.EnglishName("lt"));
        Assert.Equal("Cantonese", Languages.EnglishName("yue"));
        Assert.Null(Languages.EnglishName("xx"));
        Assert.All(new[] { "en", "lt", "lv", "et", "pl", "de", "fr", "es", "it", "nl", "sv", "fi", "uk", "ru" },
            code => Assert.Contains(code, Languages.Codes));
    }

    [Fact]
    public void ListIsSortedByTheNameShown()
    {
        var shown = Languages.All(English);
        Assert.Equal(100, shown.Count);
        Assert.Equal(new Languages.Choice("af", "Afrikaans"), shown[0]);
        Assert.Equal(new Languages.Choice("yo", "Yoruba"), shown[^1]);
        var names = shown.Select(choice => choice.Name).ToList();
        Assert.Equal(names.Order(StringComparer.Create(English, CompareOptions.IgnoreCase)), names);
        Assert.All(shown, choice => Assert.False(string.IsNullOrWhiteSpace(choice.Name)));

        var lithuanian = Languages.All(CultureInfo.GetCultureInfo("lt"));
        Assert.Equal("Vokiečių", lithuanian.First(choice => choice.Code == "de").Name);
        Assert.NotEqual(shown.Select(choice => choice.Code), lithuanian.Select(choice => choice.Code));
        Assert.Equal("German", Languages.All(English).First(choice => choice.Code == "de").Name);
    }

    [Fact]
    public void PickerStartsWithAutomaticDetectionAndKeepsAnUnlistedChoice()
    {
        var choices = Languages.Choices("", English);
        Assert.Equal(101, choices.Count);
        Assert.Equal(new Languages.Choice("", "Detect automatically"), choices[0]);
        Assert.Equal(Languages.All(English).Select(choice => choice.Code), choices.Skip(1).Select(choice => choice.Code));
        Assert.Equal(101, Languages.Choices("lt", English).Count);
        Assert.Contains(new Languages.Choice("xx", "xx"), Languages.Choices("xx", English));
        Assert.Equal(102, Languages.Choices("xx", English).Count);
    }

    [Fact]
    public void NamesFallBackToEnglishAndThenToTheCode()
    {
        Assert.Equal("Lithuanian", Languages.Name("lt", English, _ => null));
        Assert.Equal("Javanese", Languages.Name("jw", English, _ => ""));
        Assert.Equal("Hawaiian", Languages.Name("haw", English, code => code));
        Assert.Equal("xx", Languages.Name("xx", English, _ => null));
        Assert.Equal("Français", Languages.Name("fr", CultureInfo.GetCultureInfo("fr"), _ => "français"));
        Assert.Equal("German", Languages.Name("de", English));
    }

    [Fact]
    public void NamesAreShownInTheLanguageOfTheApp()
    {
        var shown = CultureInfo.CurrentUICulture;
        Assert.Equal("Vokiečių", Languages.Name("de", CultureInfo.GetCultureInfo("lt")));
        Assert.Equal(shown, CultureInfo.CurrentUICulture);
        Assert.Equal(Languages.AppCulture.TwoLetterISOLanguageName, AppLanguage.LanguageOf(L.Language));
    }
}
