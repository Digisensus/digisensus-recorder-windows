using System.Text.Json;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.Cli.Tests;

public sealed class CommandLineTests : IDisposable
{
    private readonly FakeApp app = new FakeApp().Listening();
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();

    public void Dispose() => app.Dispose();

    private int Run(params string[] arguments) => CommandLine.Run(arguments, new StringReader(""), output, error, app.Client);

    private JsonElement Sent(params string[] arguments)
    {
        Assert.Equal(0, Run(arguments));
        var request = app.Requests[^1];
        Assert.Equal("cli", AgentJson.Text(request, "client"));
        return request;
    }

    private static string Arguments(JsonElement request) => Assert.NotNull(AgentJson.Member(request, "args")).GetRawText();

    [Theory]
    [InlineData]
    [InlineData("help")]
    [InlineData("--help")]
    [InlineData("auto")]
    [InlineData("auto", "maybe")]
    [InlineData("show")]
    [InlineData("show", "latest")]
    [InlineData("search")]
    [InlineData("export")]
    [InlineData("export", "markdown")]
    [InlineData("transcribe")]
    [InlineData("summarize", "x")]
    [InlineData("set", "--title", "Budget call")]
    public void AnythingElseShowsTheUsageAndExitsWith64(params string[] arguments)
    {
        Assert.Equal(64, Run(arguments));

        Assert.Equal("", output.ToString());
        Assert.Equal(
            "Usage: recorder <command>\n"
            + "  status                          what the recorder is doing\n"
            + "  start [system|calls|chrome|<app>.exe]\n"
            + "  stop\n"
            + "  auto on|off                     automatic recording of detected calls\n"
            + "  list [--from DAY] [--to DAY] [--label NAME] [--transcribed] [--limit N]\n"
            + "  show ID                         metadata, summary and transcript\n"
            + "  search QUERY                    full-text search across transcripts\n"
            + "  export ID [markdown|text|srt|csv|json]\n"
            + "  transcribe ID | summarize ID\n"
            + "  set ID [--title TEXT] [--notes TEXT]\n"
            + "  mcp                             run as an MCP server (for AI agents)\n"
            + "\n",
            error.ToString());
        Assert.Empty(app.Requests);
    }

    [Theory]
    [InlineData("get_status", "{}", "status")]
    [InlineData("start_recording", "{}", "start")]
    [InlineData("start_recording", """{"source":"chrome"}""", "start", "chrome")]
    [InlineData("start_recording", """{"source":"Zoom.exe"}""", "start", "Zoom.exe")]
    [InlineData("stop_recording", "{}", "stop")]
    [InlineData("set_auto_record", """{"enabled":true}""", "auto", "on")]
    [InlineData("set_auto_record", """{"enabled":false}""", "auto", "off")]
    [InlineData("list_recordings", "{}", "list")]
    [InlineData("list_recordings", """{"from":"2026-09-01","has_transcript":true}""", "list", "--from", "2026-09-01", "--transcribed")]
    [InlineData("list_recordings", """{"from":"2026-09-01","has_transcript":true,"limit":5,"source_label":"Zoom","to":"2026-09-30"}""",
        "list", "--transcribed", "--limit", "5", "--label", "Zoom", "--to", "2026-09-30", "--from", "2026-09-01")]
    [InlineData("list_recordings", "{}", "list", "--limit", "many")]
    [InlineData("get_recording", """{"id":42}""", "show", "42")]
    [InlineData("search_transcripts", """{"query":"pricing"}""", "search", "pricing")]
    [InlineData("search_transcripts", """{"query":"kaina už metus"}""", "search", "kaina", "už", "metus")]
    [InlineData("export_transcript", """{"format":"markdown","id":42}""", "export", "42")]
    [InlineData("export_transcript", """{"format":"srt","id":42}""", "export", "42", "srt")]
    [InlineData("transcribe", """{"id":42}""", "transcribe", "42")]
    [InlineData("summarize", """{"id":42}""", "summarize", "42")]
    [InlineData("update_recording", """{"id":42}""", "set", "42")]
    [InlineData("update_recording", """{"id":42,"notes":"Send the quote","title":"Budget call"}""",
        "set", "42", "--title", "Budget call", "--notes", "Send the quote")]
    [InlineData("update_recording", """{"id":42,"title":""}""", "set", "42", "--title", "")]
    public void EachCommandBecomesOneRequestToTheApp(string command, string arguments, params string[] commandLine)
    {
        var request = Sent(commandLine);

        Assert.Equal(command, AgentJson.Text(request, "command"));
        Assert.Equal(arguments, Arguments(request));
        Assert.Single(app.Requests);
    }

    [Fact]
    public void TheResultIsPrintedAsIndentedJson()
    {
        app.Answer(new Dictionary<string, object?>
        {
            ["recording"] = true,
            ["elapsed_seconds"] = 83,
            ["permissions"] = new Dictionary<string, object?> { ["read_archive"] = true, ["control_recording"] = false },
            ["message"] = "Įrašoma “Zoom”",
        });

        Assert.Equal(0, Run("status"));

        Assert.Equal(string.Join("\n",
        [
            "{",
            "  \"elapsed_seconds\" : 83,",
            "  \"message\" : \"Įrašoma “Zoom”\",",
            "  \"permissions\" : {",
            "    \"control_recording\" : false,",
            "    \"read_archive\" : true",
            "  },",
            "  \"recording\" : true",
            "}",
            "",
        ]), output.ToString());
        Assert.Equal("", error.ToString());
    }

    [Fact]
    public void AnExportPrintsTheTextItself()
    {
        app.Answer(new Dictionary<string, object?> { ["format"] = "markdown", ["text"] = "# Pricing\n\n**Them** [0:01]: Labas\n" });

        Assert.Equal(0, Run("export", "42"));

        Assert.Equal("# Pricing\n\n**Them** [0:01]: Labas\n\n", output.ToString());
    }

    [Fact]
    public void AnExportWithoutTextPrintsTheReply()
    {
        app.Answer(new Dictionary<string, object?> { ["format"] = "markdown" });

        Assert.Equal(0, Run("export", "42"));

        Assert.Equal("{\n  \"format\" : \"markdown\"\n}\n", output.ToString());
    }

    [Fact]
    public void ARefusalGoesToStandardErrorAndExitsWith1()
    {
        app.Fail("Controlling recording is not allowed. The user can enable it in Settings › Advanced › AI agents.");

        Assert.Equal(1, Run("start"));

        Assert.Equal("", output.ToString());
        Assert.Equal(
            "{\n  \"error\" : \"Controlling recording is not allowed. The user can enable it in Settings › Advanced › AI agents.\"\n}\n",
            error.ToString());
    }

    [Fact]
    public void WhenTheAppIsNotRunningOrAgentsAreOffItSaysHowToTurnThemOn()
    {
        using var closed = new FakeApp();

        var exit = CommandLine.Run(["status"], new StringReader(""), output, error, closed.Client);

        Assert.Equal(1, exit);
        Assert.Equal("", output.ToString());
        Assert.Equal(
            "{\n  \"error\" : \"Digisensus Recorder isn't accepting agent commands. Open the app, go to Settings › Advanced › AI agents, "
            + "and turn on “Allow AI agents to control this app”.\"\n}\n",
            error.ToString());
    }
}
