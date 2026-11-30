namespace DigisensusRecorder.Core;

public interface IMachineDescription
{
    string DeviceName { get; }

    string? MachineModel { get; }

    string? ProcessorName { get; }

    string? OperatingSystem { get; }
}
