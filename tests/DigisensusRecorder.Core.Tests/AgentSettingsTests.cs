namespace DigisensusRecorder.Core.Tests;

public class AgentSettingsTests
{
    private readonly InMemorySettingsStore store = new();

    [Fact]
    public void AgentsAreOffAndMayOnlyReadUntilTheUserSaysOtherwise()
    {
        var settings = new AgentSettings(store);

        Assert.False(settings.IsEnabled);
        Assert.True(settings.CanReadArchive);
        Assert.False(settings.CanControlRecording);
    }

    [Fact]
    public void ChoicesAreKeptUnderTheSameKeysAsOnTheMac()
    {
        var settings = new AgentSettings(store) { IsEnabled = true, CanReadArchive = false, CanControlRecording = true };

        Assert.True(store.GetBool("agentAccess"));
        Assert.False(store.GetOptionalBool("agentReadArchive"));
        Assert.True(store.GetBool("agentControlRecording"));
        var reopened = new AgentSettings(store);
        Assert.True(reopened.IsEnabled);
        Assert.False(reopened.CanReadArchive);
        Assert.True(reopened.CanControlRecording);
        Assert.True(settings.IsEnabled);
    }
}
