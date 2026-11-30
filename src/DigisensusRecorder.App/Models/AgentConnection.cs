using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public sealed record AgentConnectionChoice(AgentConnectionClient Client, string Title);

public sealed class AgentConnection : Observable
{
    private AgentConnectionClient client = AgentConnectionClient.Claude;
    private bool copied;

    public IReadOnlyList<AgentConnectionChoice> Clients { get; } =
        [.. AgentConnectionClientExtensions.AllCases.Select(client => new AgentConnectionChoice(client, client.Title()))];

    public AgentConnectionClient Client
    {
        get => client;
        set
        {
            if (Set(ref client, value)) Changed(nameof(Command));
        }
    }

    public bool Copied
    {
        get => copied;
        set
        {
            if (Set(ref copied, value)) Changed(nameof(CopyLabel));
        }
    }

    public string CopyLabel => Copied ? L.T("Copied") : L.T("Copy");

    public string Command => CommandFor(AgentAccess.HelperPath);

    public string CommandFor(string helper) => Client.Command(helper);
}
