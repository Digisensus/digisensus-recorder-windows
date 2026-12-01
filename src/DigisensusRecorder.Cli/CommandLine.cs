using System.Globalization;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.Cli;

internal static class CommandLine
{
    public const int UsageExitCode = 64;

    public static readonly string Usage = string.Join("\n",
    [
        "Usage: recorder <command>",
        "  status                          what the recorder is doing",
        OperatingSystem.IsLinux() ? "  start [system|chrome|<app>]" : "  start [system|calls|chrome|<app>.exe]",
        "  stop",
        "  auto on|off                     automatic recording of detected calls",
        "  list [--from DAY] [--to DAY] [--label NAME] [--transcribed] [--limit N]",
        "  show ID                         metadata, summary and transcript",
        "  search QUERY                    full-text search across transcripts",
        "  export ID [markdown|text|srt|csv|json]",
        "  transcribe ID | summarize ID",
        "  set ID [--title TEXT] [--notes TEXT]",
        "  mcp                             run as an MCP server (for AI agents)",
        "",
        "",
    ]);

    private sealed class UsageRequested : Exception;

    private sealed record Request(string Command, Dictionary<string, object?> Arguments);

    private sealed class Arguments(IEnumerable<string> given)
    {
        private readonly List<string> arguments = [.. given];

        public bool IsEmpty => arguments.Count == 0;

        public string? First => arguments.Count > 0 ? arguments[0] : null;

        public string Joined => string.Join(" ", arguments);

        public string RemoveFirst()
        {
            if (arguments.Count == 0) throw new UsageRequested();
            var first = arguments[0];
            arguments.RemoveAt(0);
            return first;
        }

        public string? Option(string name)
        {
            var index = arguments.IndexOf(name);
            if (index < 0 || index + 1 >= arguments.Count) return null;
            var value = arguments[index + 1];
            arguments.RemoveRange(index, 2);
            return value;
        }

        public bool Flag(string name) => arguments.Remove(name);

        public long RecordingID() => Integer(RemoveFirst()) ?? throw new UsageRequested();
    }

    public static int Run(IEnumerable<string> commandLine, TextReader input, TextWriter output, TextWriter error, AgentSocketClient app)
    {
        Request request;
        try
        {
            var arguments = new Arguments(commandLine);
            var verb = arguments.RemoveFirst();
            if (verb == "mcp")
            {
                new McpServer(app, input, output).Run();
                return 0;
            }
            request = RequestFor(verb, arguments);
        }
        catch (UsageRequested)
        {
            error.Write(Usage);
            error.Flush();
            return UsageExitCode;
        }

        try
        {
            var result = app.Send(request.Command, request.Arguments, client: "cli");
            var text = request.Command == "export_transcript" ? AgentJson.Text(result, "text") : null;
            output.Write((text ?? AgentJson.Render(result)) + "\n");
            output.Flush();
            return 0;
        }
        catch (AppError failure)
        {
            error.Write(AgentJson.Pretty(new Dictionary<string, object?> { ["error"] = failure.Message }) + "\n");
            error.Flush();
            return 1;
        }
    }

    private static Request RequestFor(string verb, Arguments arguments)
    {
        switch (verb)
        {
            case "status":
                return new("get_status", []);
            case "start":
                return new("start_recording", arguments.First is { } source ? new() { ["source"] = source } : []);
            case "stop":
                return new("stop_recording", []);
            case "auto":
                if (arguments.First is not ("on" or "off")) throw new UsageRequested();
                return new("set_auto_record", new() { ["enabled"] = arguments.First == "on" });
            case "list":
            {
                var filters = new Dictionary<string, object?>();
                if (arguments.Option("--from") is { } from) filters["from"] = from;
                if (arguments.Option("--to") is { } to) filters["to"] = to;
                if (arguments.Option("--label") is { } label) filters["source_label"] = label;
                if (arguments.Option("--limit") is { } limit && Integer(limit) is { } count) filters["limit"] = count;
                if (arguments.Flag("--transcribed")) filters["has_transcript"] = true;
                return new("list_recordings", filters);
            }
            case "show":
                return new("get_recording", new() { ["id"] = arguments.RecordingID() });
            case "search":
                if (arguments.IsEmpty) throw new UsageRequested();
                return new("search_transcripts", new() { ["query"] = arguments.Joined });
            case "export":
            {
                var id = arguments.RecordingID();
                return new("export_transcript", new() { ["id"] = id, ["format"] = arguments.First ?? "markdown" });
            }
            case "transcribe":
                return new("transcribe", new() { ["id"] = arguments.RecordingID() });
            case "summarize":
                return new("summarize", new() { ["id"] = arguments.RecordingID() });
            case "set":
            {
                var changes = new Dictionary<string, object?> { ["id"] = arguments.RecordingID() };
                if (arguments.Option("--title") is { } title) changes["title"] = title;
                if (arguments.Option("--notes") is { } notes) changes["notes"] = notes;
                return new("update_recording", changes);
            }
            default:
                throw new UsageRequested();
        }
    }

    private static long? Integer(string text) =>
        long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) ? value : null;
}
