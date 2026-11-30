namespace DigisensusRecorder.Core.Tests;

public class TaskExportTests
{
    private readonly ActionItem[] actions =
    [
        new("Send the offer & price list", Owner.You, "by Friday", "2026-10-30"),
        new("Book a room", Owner.Them),
    ];

    [Fact]
    public void ThingsGetsEveryTaskWithItsDeadline()
    {
        var link = actions.ThingsLink(action => $"Note for {action.Text}");
        Assert.StartsWith("things:///json?data=", link);
        var data = Assert.IsType<string>(LinkReading.Query(link, "data"));
        var todos = Assert.IsAssignableFrom<IReadOnlyList<System.Text.Json.JsonElement>>(JsonRead.AsObjects(JsonRead.Parse(System.Text.Encoding.UTF8.GetBytes(data))));
        var attributes = todos.Select(todo => Assert.NotNull(todo.Obj("attributes"))).ToList();
        Assert.All(todos, todo => Assert.Equal("to-do", todo.Str("type")));
        Assert.Equal(["Send the offer & price list", "Book a room"], attributes.Select(attribute => attribute.Str("title")));
        Assert.Equal(["2026-10-30", null], attributes.Select(attribute => attribute.Str("deadline")));
        Assert.Equal("Note for Send the offer & price list", attributes[0].Str("notes"));
    }

    [Fact]
    public void OmniFocusGetsATaskPaperListInTheInbox()
    {
        var link = actions.OmniFocusLink(_ => "From the call.\nDue soon.");
        Assert.StartsWith("omnifocus:///paste?", link);
        Assert.Equal("inbox", LinkReading.Query(link, "target"));
        Assert.Equal(
            "- Send the offer & price list @due(2026-10-30)\n\tFrom the call.\n\tDue soon.\n- Book a room\n\tFrom the call.\n\tDue soon.",
            LinkReading.Query(link, "content"));
    }

    [Fact]
    public void NotesNameTheCallAndTheDueWording()
    {
        var recording = new Recording
        {
            FileName = "rec.ogg", StartedAt = DateTimeOffset.UtcNow, AutoStarted = false, Format = "ogg", SizeBytes = 0,
            Title = "Pilot planning", TranscriptStatus = TranscriptStatus.Done, FileMissing = false,
        };
        var notes = actions[0].Notes(recording);
        Assert.True(notes.Contains("“Pilot planning”") && notes.EndsWith("\nDue by Friday."));
        Assert.DoesNotContain("Due", actions[1].Notes(recording));
    }
}
