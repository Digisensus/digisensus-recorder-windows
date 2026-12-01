namespace DigisensusRecorder.Core.Tests;

public class AgentConnectionClientTests
{
    private const string Helper = @"C:\Users\Ona Petraitė\AppData\Local\Digisensus Recorder\recorder.exe";
    private const string PlainHelper = @"C:\Tools\Digisensus-Recorder_1.5\recorder.exe";

    [Fact]
    public void EveryClientHasATitle()
    {
        Assert.Equal(["Claude Code", "Codex", "Other MCP clients", "Command line"],
            AgentConnectionClientExtensions.AllCases.Select(client => client.Title()));
    }

    [Fact]
    public void ClaudeCodeAndCodexAddTheHelperAsAnMcpServer()
    {
        Assert.Equal($"claude mcp add digisensus-recorder -- \"{Helper}\" mcp", AgentConnectionClient.Claude.Command(Helper));
        Assert.Equal($"codex mcp add digisensus-recorder -- \"{Helper}\" mcp", AgentConnectionClient.Codex.Command(Helper));
    }

    [Fact]
    public void OtherClientsGetAConfigurationThatIsValidJson()
    {
        var configuration = AgentConnectionClient.Other.Command(Helper);

        Assert.Equal(
            """{"mcpServers": {"digisensus-recorder": {"command": "C:\\Users\\Ona Petraitė\\AppData\\Local\\Digisensus Recorder\\recorder.exe", "args": ["mcp"]}}}""",
            configuration);
        var server = Assert.NotNull(JsonRead.Object(configuration)?.Obj("mcpServers")?.Obj("digisensus-recorder"));
        Assert.Equal(Helper, server.Str("command"));
        Assert.Equal(["mcp"], JsonRead.AsItems(server.Member("args")).Select(argument => argument.GetString()));
    }

    [Fact]
    public void TheCommandLineExampleRunsInPowerShellEvenWithSpacesInThePath()
    {
        Assert.Equal($"& \"{Helper}\" status", AgentConnectionClient.Cli.Command(Helper));
        Assert.Equal($"{PlainHelper} status", AgentConnectionClient.Cli.Command(PlainHelper));
    }

    [Fact]
    public void APosixShellGetsNoCallOperator()
    {
        const string helper = "/home/ona petraitė/.local/bin/recorder";
        const string plainHelper = "/opt/digisensus-recorder_1.6/recorder";

        Assert.Equal($"\"{helper}\" status", AgentConnectionClient.Cli.Command(helper, CommandShell.Posix));
        Assert.Equal($"{plainHelper} status", AgentConnectionClient.Cli.Command(plainHelper, CommandShell.Posix));
        Assert.Equal($"claude mcp add digisensus-recorder -- \"{plainHelper}\" mcp", AgentConnectionClient.Claude.Command(plainHelper, CommandShell.Posix));
        Assert.Equal($"codex mcp add digisensus-recorder -- \"{helper}\" mcp", AgentConnectionClient.Codex.Command(helper, CommandShell.Posix));
    }

    [Theory]
    [InlineData("/home/a$b/recorder", "'/home/a$b/recorder'")]
    [InlineData("/home/it's/recorder", "\"/home/it's/recorder\"")]
    [InlineData("/home/it's $5/recorder", @"'/home/it'\''s $5/recorder'")]
    [InlineData(@"/home/back\slash/recorder", @"'/home/back\slash/recorder'")]
    [InlineData("/home/c:d/recorder", "\"/home/c:d/recorder\"")]
    public void APosixShellGetsSingleQuotesWhereDoubleQuotesWouldExpand(string helper, string quoted)
    {
        Assert.Equal($"{quoted} status", AgentConnectionClient.Cli.Command(helper, CommandShell.Posix));
        Assert.Equal($"claude mcp add digisensus-recorder -- {quoted} mcp", AgentConnectionClient.Claude.Command(helper, CommandShell.Posix));
    }
}
