namespace DigisensusRecorder.Core;

public interface IAgentRecorder
{
    bool IsRecording { get; }

    bool IsBusy { get; }

    TimeSpan Elapsed { get; }

    bool AutoRecord { get; set; }

    float AppLevel { get; }

    float MicLevel { get; }

    string? AutoStatus { get; }

    string? Message { get; }

    string? LastFile { get; }

    Task<bool> StartForAgent(string client, string? source);

    Task StopAsync();
}
