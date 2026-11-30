namespace DigisensusRecorder.Core;

public enum AgentConnectionClient
{
    Claude,
    Codex,
    Other,
    Cli,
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

    public static string Command(this AgentConnectionClient client, string helper) => client switch
    {
        AgentConnectionClient.Claude => $"claude mcp add digisensus-recorder -- \"{helper}\" mcp",
        AgentConnectionClient.Codex => $"codex mcp add digisensus-recorder -- \"{helper}\" mcp",
        AgentConnectionClient.Other =>
            """{"mcpServers": {"digisensus-recorder": {"command": """ + JsonText.Pretty(helper) + """, "args": ["mcp"]}}}""",
        _ => NeedsNoQuotes(helper) ? $"{helper} status" : $"& \"{helper}\" status",
    };

    private static bool NeedsNoQuotes(string path) =>
        path.Length > 0 && path.All(character => char.IsAsciiLetterOrDigit(character) || character is '\\' or '/' or ':' or '.' or '_' or '-');
}
