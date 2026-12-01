using System.ComponentModel;
using System.Diagnostics;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.Cli;

internal static class RecorderApp
{
    public static string ExecutableName { get; } = OperatingSystem.IsWindows() ? "DigisensusRecorder.exe" : "digisensus-recorder";

    public static void Open()
    {
        var executable = AppImageRun.Current?.Image ?? Path.Combine(AppContext.BaseDirectory, ExecutableName);
        if (!File.Exists(executable)) return;
        try
        {
            using var started = Process.Start(OperatingSystem.IsWindows()
                ? new ProcessStartInfo(executable, AppLaunch.Hidden) { UseShellExecute = true }
                : Detached(executable));
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
        }
    }

    private static ProcessStartInfo Detached(string executable)
    {
        var shell = new ProcessStartInfo("/bin/sh") { UseShellExecute = false };
        shell.ArgumentList.Add("-c");
        shell.ArgumentList.Add("\"$0\" \"$1\" </dev/null >/dev/null 2>&1 &");
        shell.ArgumentList.Add(executable);
        shell.ArgumentList.Add(AppLaunch.Hidden);
        return shell;
    }
}
