namespace DigisensusRecorder.Core.Tests;

public class TopicGroupTests
{
    private static List<ActionItem> Actions(params string?[] topics) =>
        [.. topics.Select((topic, index) => new ActionItem($"Task {index}", index % 2 == 0 ? Owner.You : Owner.Them, Topic: topic))];

    [Fact]
    public void AShortListIsNotSplitIntoTopics()
    {
        var groups = TopicGroup.Grouping(Actions("Pricing", "Rollout", "Pricing"), action => action.Topic);
        Assert.True(groups.Count == 1 && groups[0].Topic is null && groups[0].Entries.Count == 3);
    }

    [Fact]
    public void ALongListIsGroupedInTheOrderTopicsFirstCameUp()
    {
        var groups = TopicGroup.Grouping(Actions("Rollout", "Pricing", "rollout", null, "Pricing", "Rollout"), action => action.Topic);
        Assert.Equal(["Rollout", "Pricing", "Other"], groups.Select(group => group.Topic));
        Assert.Equal([0, 2, 5], groups[0].Entries.Select(entry => entry.Index));
    }

    [Fact]
    public void ATopicNamedOtherAndNoTopicStayApart()
    {
        var groups = TopicGroup.Grouping(Actions("Other", null, "Other", null, "Pricing", null), action => action.Topic);
        Assert.Equal(groups.Count, groups.Select(group => group.Id).Distinct().Count());
        Assert.Equal(3, groups.Count);
    }

    [Fact]
    public void AFilterKeepsTheOriginalIndexes()
    {
        var groups = TopicGroup.Grouping(Actions(new string?[8]), action => action.Topic, include: action => action.Owner == Owner.Them);
        Assert.Equal([1, 3, 5, 7], groups.SelectMany(group => group.Entries).Select(entry => entry.Index));
    }
}

public class DecisionTextTests
{
    [Fact]
    public void WhoDecidedIsOneSentence()
    {
        Assert.Equal("suggested by Them, agreed by Both", new Decision("Go", ProposedBy: Owner.Them, AgreedBy: Owner.Both).WhoDecided);
        Assert.Equal("suggested by You", new Decision("Go", ProposedBy: Owner.You).WhoDecided);
        Assert.Equal("agreed by Them", new Decision("Go", AgreedBy: Owner.Them).WhoDecided);
        Assert.Empty(new Decision("Go").WhoDecided);
    }
}
