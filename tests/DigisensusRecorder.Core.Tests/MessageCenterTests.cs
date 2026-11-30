namespace DigisensusRecorder.Core.Tests;

public class MessageCenterTests : IDisposable
{
    private const string TwoMessages = """
        {"messages":[
          {"id":7,"title":"Version 1.5","summary":"Speakers and search.","html":"<p>New</p>","published_at":"2026-11-28T09:00:00.250Z","updated_at":"2026-11-28T09:00:00Z"},
          {"id":3,"title":"Welcome","summary":"Hello.","html":"<p>Hi</p>","published_at":"2026-10-01T09:00:00Z","updated_at":"2026-10-02T09:00:00+02:00"}
        ]}
        """;

    private readonly World world = new();
    private readonly ImpatientTime time = new(new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero));

    public void Dispose() => world.Dispose();

    private MessageCenter Center() => new(
        world.Http, new UsageStatistics(world.Settings, world.AppVersion, new FakeMachine(), world.Language), world.Settings,
        new Uri("https://recorder.example"), world.Log, time);

    [Fact]
    public async Task NewMessagesAreKeptAnnouncedOnceAndAskedForByTag()
    {
        var center = Center();
        var announced = new List<IReadOnlyList<BroadcastMessage>>();
        var withdrawn = new List<IReadOnlyList<long>>();
        center.Announced += announced.Add;
        center.Withdrawn += withdrawn.Add;

        world.Network.Enqueue(200, TwoMessages, new Dictionary<string, string> { ["ETag"] = "\"v1\"" });
        await center.PollAsync();
        Assert.Equal([7, 3], center.Messages.Select(message => message.Id));
        Assert.Equal(new DateTimeOffset(2026, 11, 28, 9, 0, 0, 250, TimeSpan.Zero), center.Messages[0].PublishedAt);
        Assert.Equal(new DateTimeOffset(2026, 10, 2, 7, 0, 0, TimeSpan.Zero), center.Messages[1].UpdatedAt);
        Assert.Equal(2, center.UnreadCount);
        Assert.Equal([7], Assert.Single(announced).Select(message => message.Id));
        Assert.Equal(7, world.Settings.GetInteger("messagesNotifiedThrough"));
        var first = world.Network.Requests[0];
        Assert.Equal("https://recorder.example/v1/messages", first.Url.AbsoluteUri);
        Assert.True(first.Header("X-App-Launch") == "1" && first.Header("If-None-Match") is null && first.Header("Authorization") is null);
        Assert.Equal(world.AppVersion.DeviceID, first.Header("X-Device-ID"));

        world.Network.Enqueue(304, "");
        await center.PollAsync();
        var second = world.Network.Requests[1];
        Assert.True(second.Header("If-None-Match") == "\"v1\"" && second.Header("X-App-Launch") is null);
        Assert.Single(announced);

        center.MarkRead(3);
        center.MarkRead(3);
        center.MarkRead(99);
        center.MarkRead(null);
        center.Selected = 3;
        Assert.Equal(1, center.UnreadCount);
        Assert.Equal([3], Assert.Single(withdrawn));
        Assert.Equal("message-3", MessageCenter.NotificationID(3));

        var relaunched = Center();
        Assert.Equal(center.Messages.Select(message => message with { PublishedAt = message.PublishedAt.AddMilliseconds(-message.PublishedAt.Millisecond) }),
            relaunched.Messages);
        Assert.Equal([3], relaunched.Read);
        world.Network.Enqueue(200, """{"messages":[{"id":7,"title":"Version 1.5","summary":"Speakers and search.","html":"<p>New</p>","published_at":"2026-11-28T09:00:00Z","updated_at":"2026-11-29T09:00:00Z"}]}""");
        await relaunched.PollAsync();
        Assert.True(world.Network.Requests[^1].Header("If-None-Match") == "\"v1\"" && world.Network.Requests[^1].Header("X-App-Launch") == "1");
        Assert.Empty(relaunched.Read);
        Assert.Equal(1, relaunched.UnreadCount);
        Assert.Single(announced);
        Assert.StartsWith("{\"messages\":[{\"html\":\"<p>New<\\/p>\",\"id\":7,\"published_at\":\"2026-11-28T09:00:00Z\"", world.Settings.GetString("messagesCache"));
    }

    [Fact]
    public async Task BadAnswersLeaveTheMessagesAlone()
    {
        var center = Center();
        world.Network.Enqueue(200, TwoMessages);
        await center.PollAsync();

        world.Network.Enqueue(500, "down");
        await center.PollAsync();
        world.Network.Enqueue(200, """{"messages":[{"id":"nine","title":"Broken"}]}""");
        await center.PollAsync();
        world.Network.Enqueue(200, "<html>");
        await center.PollAsync();
        Assert.Equal([7, 3], center.Messages.Select(message => message.Id));
        Assert.Contains("messages: server answered 500", world.Log.Lines);
        Assert.Equal(3, world.Log.Lines.Count(line => line.StartsWith("messages: ")));

        world.Network.Enqueue(200, "{}");
        var withdrawn = new List<long>();
        center.Withdrawn += withdrawn.AddRange;
        center.Selected = 7;
        await center.PollAsync();
        Assert.Empty(center.Messages);
        Assert.Null(center.Selected);
        Assert.Equal([7, 3], withdrawn);

        var sample = new BroadcastMessage(1, "Sample", "A sample.", "<p>Sample</p>", time.GetUtcNow(), time.GetUtcNow());
        center.ShowSample(sample);
        Assert.True(center.Selected == 1 && center.Messages.Single() == sample);
    }

    [Fact]
    public async Task OnlyTheNewestFewRecentMessagesAreAnnounced()
    {
        var center = Center();
        var announced = new List<long>();
        center.Announced += messages => announced.AddRange(messages.Select(message => message.Id));
        var list = string.Join(",", Enumerable.Range(1, 5).Select(id =>
            $$"""{"id":{{id}},"title":"T","summary":"S","html":"","published_at":"2026-11-2{{id}}T09:00:00Z","updated_at":"2026-11-2{{id}}T09:00:00Z"}"""));
        world.Network.Enqueue(200, $$"""{"messages":[{{list}}]}""");
        await center.PollAsync();
        Assert.Equal([5, 4, 3], announced);
        Assert.Equal(TimeSpan.FromMinutes(15), MessageCenter.Interval);
    }
}
