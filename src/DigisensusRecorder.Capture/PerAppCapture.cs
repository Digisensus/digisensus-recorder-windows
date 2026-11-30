namespace DigisensusRecorder.Capture;

public static class PerAppCapture
{
    private static readonly Version FirstWindowsWithIt = new(10, 0, 19041);

    public static bool IsOffered => Environment.OSVersion.Version >= FirstWindowsWithIt;
}
