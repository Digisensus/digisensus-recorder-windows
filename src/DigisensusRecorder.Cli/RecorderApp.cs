using System.ComponentModel;
using System.Diagnostics;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.Cli;

internal static class RecorderApp
{
    public const string ExecutableName = "DigisensusRecorder.exe";

    public static void Open()
    {
        var executable = Path.Combine(AppContext.BaseDirectory, ExecutableName);
        if (!File.Exists(executable)) return;
        try
        {
            using var started = Process.Start(new ProcessStartInfo(executable, AppLaunch.Hidden) { UseShellExecute = true });
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
        }
    }
}
