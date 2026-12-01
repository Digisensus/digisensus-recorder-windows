namespace DigisensusRecorder.Core;

public enum AgentConnectionClient
{
    Claude,
    Codex,
    Other,
    Cli,
}

public enum CommandShell
{
    PowerShell,
    Posix,
}

public static class AgentConnectionClientExtensions
{
    public static IReadOnlyList<AgentConnectionClient> AllCases { get; } =
        [AgentConnectionClient.Claude, AgentConnectionClient.Codex, AgentConnectionClient.Other, AgentConnectionClient.Cli];

    public static string Title(this AgentConnectionClient client) => client switch
    {
        AgentConnectionClient.Claude => L.T("Claude Code"),
        AgentConnectionClient.Codex => L.T("Codex"),
        AgentConnectionClient.Other => L.T("Other MCP clients"),
        _ => L.T("Command line"),
    };

    public static string Command(this AgentConnectionClient client, string helper, CommandShell shell = CommandShell.PowerShell) =>
        client switch
        {
            AgentConnectionClient.Claude => $"claude mcp add digisensus-recorder -- {Quoted(helper, shell)} mcp",
            AgentConnectionClient.Codex => $"codex mcp add digisensus-recorder -- {Quoted(helper, shell)} mcp",
            AgentConnectionClient.Other =>
                """{"mcpServers": {"digisensus-recorder": {"command": """ + JsonText.Pretty(helper) + """, "args": ["mcp"]}}}""",
            _ => NeedsNoQuotes(helper, shell) ? $"{helper} status" : $"{CallOperator(shell)}{Quoted(helper, shell)} status",
        };

    private static string CallOperator(CommandShell shell) => shell == CommandShell.PowerShell ? "& " : "";

    private static string Quoted(string path, CommandShell shell) =>
        shell == CommandShell.PowerShell || !path.Any(ExpandsInDoubleQuotes) ? $"\"{path}\"" : $"'{path.Replace("'", "'\\''")}'";

    private static bool ExpandsInDoubleQuotes(char character) => character is '"' or '$' or '`' or '\\' or '!';

    private static bool NeedsNoQuotes(string path, CommandShell shell) =>
        path.Length > 0 && path.All(character => char.IsAsciiLetterOrDigit(character)
            || character is '/' or '.' or '_' or '-'
            || (shell == CommandShell.PowerShell && character is '\\' or ':'));
}
