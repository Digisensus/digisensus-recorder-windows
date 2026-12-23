namespace DigisensusRecorder.Core.Tests;

public class WebCallsTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

    private readonly WebCalls calls = new();

    private CallIdentity Identify(double seconds, params string[] titles) =>
        calls.Identify("Chrome", "chrome.exe", titles, Noon.AddSeconds(seconds));

    [Fact]
    public void AMeetingInAWindowTitleIsACall()
    {
        Assert.Equal(new CallIdentity("web:Meet", "Meet", "chrome.exe", RecordingChoice.Record), Identify(0, "Meet - abc-defg-hij - Google Chrome"));
        Assert.Equal("Teams", WebCalls.MeetingIn(["Inbox", "Weekly sync | Microsoft Teams - Brave"]));
    }

    [Theory]
    [InlineData("Meet the new Mac - YouTube - Google Chrome")]
    [InlineData("weather - Google Search - Google Chrome")]
    [InlineData("Google - Google Chrome")]
    public void VideosAndSearchesAreNeverCalls(string title)
    {
        Assert.Equal(RecordingChoice.Never, Identify(0, title).Usual);
        Assert.Null(WebCalls.MeetingIn([title]));
    }

    [Fact]
    public void AnotherPageIsAskedAboutButABrowserWithoutTitlesIsRecorded()
    {
        Assert.Equal(new CallIdentity("Chrome", "Chrome", "chrome.exe", null), Identify(0, "ChatGPT - Google Chrome"));
        Assert.Equal(new CallIdentity("Chrome", "Chrome", "chrome.exe", RecordingChoice.Record), Identify(60));
    }

    [Fact]
    public void AVideoInAWindowBehindDoesNotSilenceAnotherPage()
    {
        Assert.Null(Identify(0, "Room 5 - Google Chrome", "Music - YouTube - Google Chrome").Usual);
    }

    [Fact]
    public void AMeetingKeepsItsNameWhenAnotherTabIsShown()
    {
        Identify(0, "Meet - abc-defg-hij - Google Chrome");
        for (var second = 1; second < 60; second++) Assert.Equal("Meet", Identify(second, "Quarterly numbers - Google Docs - Google Chrome").Name);
        Assert.Equal("Google Docs", Identify(70, "Quarterly numbers - Google Docs - Google Chrome").Name);
    }

    [Fact]
    public void APageIsOnlyRenamedWhileTheCallIsYoung()
    {
        Assert.Equal("Chrome", Identify(0, "ChatGPT - Google Chrome").Name);
        Assert.Equal("Meet", Identify(3, "Meet - abc-defg-hij - Google Chrome").Name);
        for (var second = 100; second <= 112; second++) Identify(second, "ChatGPT - Google Chrome");
        Assert.Equal("Chrome", Identify(113, "general - Slack - Google Chrome").Name);
    }
}
