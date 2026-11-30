namespace DigisensusRecorder.Cli;

internal static class QuitSignal
{
    public const string Name = "DigisensusRecorder.HelperQuit";

    public static void ExitWhenAsked()
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            var asked = new EventWaitHandle(false, EventResetMode.ManualReset, Name);
            ThreadPool.RegisterWaitForSingleObject(asked, (_, _) => Environment.Exit(0), null, Timeout.Infinite, executeOnlyOnce: true);
        }
        catch (Exception error) when (error is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException)
        {
        }
    }
}
