namespace DigisensusRecorder.Core.Tests;

public class CallRulesTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
    private static readonly CallIdentity Zoom = new("Zoom", "Zoom", "zoom.exe", RecordingChoice.Record);
    private static readonly CallIdentity Unknown = new("talk.exe", "Talk", "talk.exe", null);
    private static readonly CallIdentity Chrome = new("Chrome", "Chrome", "chrome.exe", RecordingChoice.Record);
    private static readonly CallIdentity Meet = new("web:Meet", "Meet", "chrome.exe", RecordingChoice.Record);
    private static readonly CallIdentity YouTube = new("web:YouTube", "YouTube", "chrome.exe", RecordingChoice.Never);

    private readonly InMemorySettingsStore settings = new();

    [Fact]
    public void KnownAppsAreRecordedAndUnknownOnesAreAskedAbout()
    {
        var rules = new CallRules(settings);
        Assert.Equal(RecordingChoice.Record, rules.ChoiceFor(Zoom));
        Assert.Equal(RecordingChoice.Never, rules.ChoiceFor(YouTube));
        Assert.Null(rules.ChoiceFor(Unknown));
        rules.NewApps = NewAppPolicy.Record;
        Assert.Equal(RecordingChoice.Record, rules.ChoiceFor(Unknown));
        Assert.Equal(RecordingChoice.Never, rules.ChoiceFor(YouTube));
        rules.NewApps = NewAppPolicy.Ignore;
        Assert.Equal(RecordingChoice.Never, rules.ChoiceFor(Unknown));
    }

    [Fact]
    public void RulesSurviveARestart()
    {
        var rules = new CallRules(settings) { NewApps = NewAppPolicy.Ignore };
        rules.NoteUse(Zoom, Noon);
        rules.Set(RecordingChoice.Never, Zoom.Rule(RecordingChoice.Never));
        var reopened = new CallRules(settings);
        Assert.Equal(new AppRule("Zoom", "Zoom", "zoom.exe", Noon, RecordingChoice.Never), Assert.Single(reopened.Listed()));
        Assert.Equal(NewAppPolicy.Ignore, reopened.NewApps);
    }

    [Fact]
    public void TheListPutsRecentlyUsedAppsFirst()
    {
        var rules = new CallRules(settings);
        rules.NoteUse(Unknown, Noon);
        rules.NoteUse(Meet, Noon.AddMinutes(1));
        Assert.Equal(["Meet", "Talk"], rules.Listed().Select(rule => rule.Name));
    }

    [Fact]
    public void ARecordingTakesTheMeetingsNameOnceTheWebsiteIsKnown()
    {
        var rules = new CallRules(settings);
        Assert.Equal(Meet, rules.Continuation(Chrome, [Zoom, Meet]));
        Assert.Equal(Chrome, rules.Continuation(Chrome, [YouTube]));
        Assert.Null(rules.Continuation(Chrome, [Zoom]));
        rules.Set(RecordingChoice.Never, Meet.Rule(RecordingChoice.Never));
        Assert.Null(rules.Continuation(Chrome, [Meet]));
    }

    [Fact]
    public void ACallCountsAfterThreePollsInARow()
    {
        var watch = new CallWatch(new CallRules(settings));
        Assert.False(watch.Follow([Zoom], null, true, Noon).IsSteady);
        Assert.False(watch.Follow([Zoom], null, true, Noon).IsSteady);
        Assert.Equal(new CallNews(Zoom, true, null), watch.Follow([Zoom], null, true, Noon));
        watch.Follow([], null, true, Noon);
        Assert.False(watch.Follow([Zoom], null, true, Noon).IsSteady);
    }

    [Fact]
    public void AnUnknownAppIsAskedAboutOnceAndNotDuringARecording()
    {
        var rules = new CallRules(settings);
        var watch = new CallWatch(rules);
        for (var poll = 0; poll < 5; poll++) Assert.Null(watch.Follow([Zoom, Unknown], Zoom, false, Noon).Unknown);
        Assert.Equal(new CallNews(null, false, Unknown), watch.Follow([Unknown], null, true, Noon));
        Assert.Equal(new CallNews(null, false, null), watch.Follow([Unknown], null, true, Noon));
        rules.Set(RecordingChoice.Record, Unknown.Rule(RecordingChoice.Record));
        Assert.Equal(new CallNews(Unknown, true, null), watch.Follow([Unknown], null, true, Noon));
    }

    [Fact]
    public void AnAppThatIsNeverRecordedDoesNotHideACall()
    {
        var watch = new CallWatch(new CallRules(settings));
        Assert.Equal(Zoom, watch.Follow([YouTube, Zoom], null, true, Noon).Ongoing);
        Assert.Null(watch.Follow([YouTube], null, true, Noon).Ongoing);
    }

    [Fact]
    public void FileNamesTakeNoCharactersThatWindowsRefuses()
    {
        Assert.Equal("A-B- Talk-", new CallIdentity("x", "A/B: Talk?", null, null).FileLabel);
    }
}
