namespace DigisensusRecorder.Capture;

public sealed record CaptureStatistics(
    string Name,
    string Format,
    int SampleRate,
    long Packets,
    long Frames,
    long SilentPackets,
    long Discontinuities,
    long PacketsWithoutDeviceTime,
    TimeSpan? FirstTime,
    TimeSpan? LastTime,
    float Peak,
    TimeSpan LongestGap,
    TimeSpan LongestGapAt);
