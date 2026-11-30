using System.Diagnostics;

namespace DigisensusRecorder.Capture;

internal static class AudioTime
{
    private static readonly double TicksPerCount = TimeSpan.TicksPerSecond / (double)Stopwatch.Frequency;

    public static TimeSpan Now => TimeSpan.FromTicks((long)(Stopwatch.GetTimestamp() * TicksPerCount));

    public static TimeSpan Of(int frames, int sampleRate) => TimeSpan.FromTicks(frames * TimeSpan.TicksPerSecond / sampleRate);
}
