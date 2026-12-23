using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;

namespace DigisensusRecorder.Capture;

internal sealed record ProgramDescription(string Name, bool IsPartOfWindows)
{
    private static readonly HashSet<string> WindowsPrograms = new(StringComparer.OrdinalIgnoreCase)
    {
        "svchost.exe", "audiodg.exe", "explorer.exe", "runtimebroker.exe", "systemsettings.exe", "searchhost.exe", "textinputhost.exe",
        "voiceaccess.exe", "narrator.exe", "soundrec.exe", "voicerecorder.exe", "windowscamera.exe", "snippingtool.exe",
        "gamebar.exe", "gamebarftserver.exe",
    };

    private static readonly string WindowsFolder =
        Path.TrimEndingDirectorySeparator(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) + Path.DirectorySeparatorChar;

    private static readonly ConcurrentDictionary<string, ProgramDescription> Known = new(StringComparer.OrdinalIgnoreCase);

    public static ProgramDescription Of(uint processId, string executableName) =>
        Known.GetOrAdd(executableName, name => Read(processId, name));

    private static ProgramDescription Read(uint processId, string executableName)
    {
        var name = Path.GetFileNameWithoutExtension(executableName);
        if (WindowsPrograms.Contains(executableName)) return new ProgramDescription(name, true);
        try
        {
            using var process = Process.GetProcessById((int)processId);
            if (process.MainModule is not { } program) return new ProgramDescription(name, false);
            var described = program.FileVersionInfo.FileDescription?.Trim();
            return new ProgramDescription(
                described is { Length: > 0 } ? described : name,
                program.FileName.StartsWith(WindowsFolder, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception or NotSupportedException)
        {
            return new ProgramDescription(name, false);
        }
    }
}
