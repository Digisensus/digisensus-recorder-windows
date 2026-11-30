using System.Globalization;

namespace DigisensusRecorder.Core.Tests;

public class AppLanguageTests
{
    [Fact]
    public void OffersTwentyFiveLanguagesWithTheirOwnNames()
    {
        Assert.True(AppLanguage.Codes.Count == 25 && AppLanguage.Codes.Distinct().Count() == 25);
        Assert.Equal("Lietuvių", AppLanguage.NativeName("lt"));
        Assert.Equal("Deutsch", AppLanguage.NativeName("de"));
        Assert.Equal("Bahasa Indonesia", AppLanguage.NativeName("id"));
        Assert.Equal("Chinese, Simplified", AppLanguage.EnglishName("zh-Hans"));
        Assert.Equal("Portuguese (Brazil)", AppLanguage.EnglishName("pt-BR"));
    }

    [Fact]
    public void DatesAreWrittenInTheAppLanguageWithTheSystemRegion()
    {
        var british = CultureInfo.GetCultureInfo("en-GB");
        var lithuanian = CultureInfo.GetCultureInfo("lt-LT");
        var day = new DateTime(2026, 9, 30);
        Assert.Same(british, AppLanguage.FormattingCulture("en", british));
        Assert.Same(lithuanian, AppLanguage.FormattingCulture("lt", lithuanian));
        Assert.Equal("rugsėjis", day.ToString("MMMM", AppLanguage.FormattingCulture("lt", british)));
        Assert.Equal("September", day.ToString("MMMM", AppLanguage.FormattingCulture("en", lithuanian)));
        Assert.Equal("setembro", day.ToString("MMMM", AppLanguage.FormattingCulture("pt-BR", british)));
        Assert.Equal("九月", day.ToString("MMMM", AppLanguage.FormattingCulture("zh-Hans", british)));
        var arabic = AppLanguage.FormattingCulture("ar", british);
        Assert.IsType<GregorianCalendar>(arabic.Calendar);
        Assert.Equal("30 سبتمبر 2026", day.ToString("d MMMM yyyy", arabic));
    }

    [Fact]
    public void MonthsAreTheOnesTheCalendarGridShows()
    {
        var day = new DateTime(2026, 11, 30);
        var saudi = CultureInfo.GetCultureInfo("ar-SA");
        foreach (var language in new[] { "ar", "en", "lt" })
        {
            var culture = AppLanguage.FormattingCulture(language, saudi);
            Assert.Equal("11 2026", day.ToString("M yyyy", culture));
            Assert.Equal(CultureInfo.GetCultureInfo(language).DateTimeFormat.MonthNames[10], day.ToString("MMMM", culture));
        }
        var thai = CultureInfo.GetCultureInfo("th-TH");
        Assert.Same(thai, AppLanguage.FormattingCulture("th", thai));
        Assert.Equal("11 2569", day.ToString("M yyyy", thai));
    }

    [Fact]
    public void TextRunsTheWayItsFirstLetterDoes()
    {
        Assert.True(AppLanguage.StartsRightToLeft("مرحبا بالجميع"));
        Assert.True(AppLanguage.StartsRightToLeft("12:30 «שלום» hello"));
        Assert.False(AppLanguage.StartsRightToLeft("Hello مرحبا"));
        Assert.False(AppLanguage.StartsRightToLeft("… 2026 – Sveiki"));
        Assert.False(AppLanguage.StartsRightToLeft("日本語"));
        Assert.Null(AppLanguage.StartsRightToLeft("12:30 – ٣"));
        Assert.Null(AppLanguage.StartsRightToLeft(""));
    }

    [Fact]
    public void MacOSLanguagesMapToTheClosestOneTheAppHas()
    {
        Assert.Equal("lt", AppLanguage.Supported("lt"));
        Assert.Equal("en", AppLanguage.Supported("en-GB"));
        Assert.Equal("zh-Hant", AppLanguage.Supported("zh-TW"));
        Assert.Equal("zh-Hans", AppLanguage.Supported("zh-Hans-CN"));
        Assert.Equal("pt-BR", AppLanguage.Supported("pt-PT"));
        Assert.Null(AppLanguage.Supported("fi"));
    }

    [Fact]
    public void SummaryRuleNamesTheLanguageOrFollowsTheCall()
    {
        var lithuanian = SummaryLanguage.Rule("lt");
        Assert.StartsWith("Write every text value in Lithuanian, whatever language the call is in.", lithuanian);
        Assert.True(lithuanian.Contains("\"owner\"") && lithuanian.Contains("in English exactly as specified"));
        Assert.StartsWith("Write every text value in the language the transcript is mostly in.", SummaryLanguage.Rule(SummaryLanguage.MatchesCall));
    }

    [Fact]
    public void LanguageIsOfferedOnceToPeopleWhoSetUpAnEarlierVersion()
    {
        var defaults = new InMemorySettingsStore();
        Assert.False(LanguageOffer.IsDue(defaults, chosen: ""));
        defaults.Set(LanguageOffer.OnboardingDoneKey, true);
        Assert.True(LanguageOffer.IsDue(defaults, chosen: ""));
        Assert.False(LanguageOffer.IsDue(defaults, chosen: "lt"));
        LanguageOffer.MarkMade(defaults);
        Assert.False(LanguageOffer.IsDue(defaults, chosen: ""));
    }

    [Fact]
    public void WindowsLanguageNamesMapToTheClosestOneTheAppHas()
    {
        Assert.Equal("zh-Hant", AppLanguage.Supported("zh-HK"));
        Assert.Equal("zh-Hans", AppLanguage.Supported("zh-CN"));
        Assert.Equal("zh-Hans", AppLanguage.Supported("zh"));
        Assert.Equal("he", AppLanguage.Supported("iw-IL"));
        Assert.Equal("pt-BR", AppLanguage.Supported("pt_PT"));
        Assert.Null(AppLanguage.Supported("en-Dsrt"));
        Assert.Equal(25, AppLanguage.ByNativeName.Count);
    }

    [Fact]
    public void TheChosenLanguageIsKeptAndFollowedByTheSummary()
    {
        var defaults = new InMemorySettingsStore();
        var unsupported = new AppLanguageSettings(defaults, new FakeSystemLanguages("fi-FI", "de-DE"));
        Assert.Equal("", unsupported.Chosen);
        Assert.False(unsupported.SpeaksSystemLanguage);
        Assert.Equal("de", unsupported.InUse);
        Assert.Equal("fi", unsupported.SystemLanguageCode);
        Assert.StartsWith("Write every text value in the language the transcript is mostly in.",
            SummaryLanguage.Rule(SummaryLanguage.FollowsApp, unsupported));

        unsupported.Apply("he");
        Assert.True(defaults.GetBool(AppLanguageSettings.TextDirectionKey) && defaults.GetBool(LanguageOffer.Key));
        var relaunched = new AppLanguageSettings(defaults, new FakeSystemLanguages("fi-FI"));
        Assert.Equal("he", relaunched.Chosen);
        Assert.StartsWith("Write every text value in Hebrew, whatever language the call is in.",
            SummaryLanguage.Rule(SummaryLanguage.FollowsApp, relaunched));

        relaunched.Apply("");
        Assert.Equal("", relaunched.Chosen);
        Assert.Null(defaults.Get(AppLanguageSettings.TextDirectionKey));
        var german = new AppLanguageSettings(defaults, new FakeSystemLanguages("de-AT"));
        Assert.StartsWith("Write every text value in German,", SummaryLanguage.Rule(SummaryLanguage.FollowsApp, german));
        Assert.Equal(SummaryLanguage.FollowsApp, SummaryLanguage.Chosen(defaults));
    }
}
