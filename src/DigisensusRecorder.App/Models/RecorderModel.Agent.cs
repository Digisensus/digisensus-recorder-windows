using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public sealed partial class RecorderModel : IAgentRecorder
{
    public INotifier Notifier { get; set; } = NoNotifier.Instance;

    public async Task<bool> StartForAgent(string client, string? source)
    {
        if (source is null) await StartAsync();
        else await StartUsing(source);
        if (IsRecording)
        {
            Notify(L.T("Recording started by an AI agent"), L.T("“{0}” started this recording.", client));
        }
        return IsRecording;
    }

    private void Notify(string title, string body) => Notifier.Notify(title, body);

    private async Task StartUsing(string usingSource)
    {
        var chosen = Source;
        var wasListed = Apps.Any(choice => SameSource(choice.Source, usingSource));
        Source = usingSource;
        try
        {
            await StartAsync();
        }
        finally
        {
            Source = chosen;
            if (!wasListed && !SameSource(chosen, usingSource)
                && Apps.FirstOrDefault(choice => SameSource(choice.Source, usingSource)) is { } added)
            {
                Apps.Remove(added);
            }
        }
    }
}
