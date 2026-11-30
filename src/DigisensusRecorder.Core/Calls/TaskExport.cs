namespace DigisensusRecorder.Core;

public enum TaskApp
{
    Reminders,
    Things,
    OmniFocus,
}

public static class TaskAppExtensions
{
    public static string RawValue(this TaskApp app) => app switch
    {
        TaskApp.Reminders => "reminders",
        TaskApp.Things => "things",
        _ => "omniFocus",
    };

    public static string Title(this TaskApp app) => app switch
    {
        TaskApp.Reminders => L.T("Reminders"),
        TaskApp.Things => "Things",
        _ => "OmniFocus",
    };
}

public sealed record TaskExportNotice(string Text, bool IsError);

public sealed class TaskExportError : Exception
{
    public enum Kind
    {
        RemindersDenied,
        NoRemindersList,
        NoLink,
    }

    private TaskExportError(Kind reason, string message) : base(message) => Reason = reason;

    public Kind Reason { get; }

    public static TaskExportError RemindersDenied() => new(Kind.RemindersDenied,
        L.T("Allow Digisensus Recorder in System Settings › Privacy & Security › Reminders."));

    public static TaskExportError NoRemindersList() => new(Kind.NoRemindersList,
        L.T("Reminders has no default list. Choose one in Reminders › Settings."));

    public static TaskExportError NoLink() => new(Kind.NoLink, L.T("These tasks could not be put into a link for that app."));
}

public static class TaskExport
{
    public static string TasksAddedNotice(int count) => L.T("Added {0} tasks to Reminders.", count);

    public static string ThingsLink(this IEnumerable<ActionItem> actions, Func<ActionItem, string> notes)
    {
        var todos = actions.Select(action => new Dictionary<string, object?>
        {
            ["type"] = "to-do",
            ["attributes"] = JsonText.WithoutNulls(("title", action.Text), ("notes", notes(action)), ("deadline", action.DueDate)),
        }).ToList();
        return Links.Link("", "/json", [("data", JsonText.Compact(todos))], scheme: "things");
    }

    public static string OmniFocusLink(this IEnumerable<ActionItem> actions, Func<ActionItem, string> notes)
    {
        var taskPaper = actions.Select(action =>
        {
            var due = action.DueDate is { } date ? $" @due({date})" : "";
            var noteLines = notes(action).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => "\t" + line);
            return string.Join("\n", new[] { "- " + action.Text + due }.Concat(noteLines));
        });
        return Links.Link("", "/paste", [("target", "inbox"), ("content", string.Join("\n", taskPaper))], scheme: "omnifocus");
    }
}
