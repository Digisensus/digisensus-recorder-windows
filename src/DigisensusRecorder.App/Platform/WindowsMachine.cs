using System.Globalization;
using System.Runtime.InteropServices;
using DigisensusRecorder.Core;
using Microsoft.Win32;
using Windows.System.UserProfile;

namespace DigisensusRecorder.App;

public sealed class WindowsMachine : IHardwareIdentity, IMachineDescription, ISystemLanguages
{
    public string? HardwareId { get; } = Text(@"SOFTWARE\Microsoft\Cryptography", "MachineGuid");

    public string DeviceName => Environment.MachineName;

    public string? MachineModel { get; } = Text(@"HARDWARE\DESCRIPTION\System\BIOS", "SystemProductName");

    public string? ProcessorName { get; } = Text(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString");

    public string? OperatingSystem { get; } = WindowsAppInfo.OperatingSystem;

    public IReadOnlyList<string> PreferredLanguages { get; } = Languages();

    private static string? Text(string key, string name)
    {
        try
        {
            using var view = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var opened = view.OpenSubKey(key);
            return (opened?.GetValue(name) as string)?.Trim() is { Length: > 0 } text ? text : null;
        }
        catch (Exception error) when (error is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    private static IReadOnlyList<string> Languages()
    {
        var shown = CultureInfo.CurrentUICulture.Name;
        List<string> wanted = shown.Length > 0 ? [shown] : [];
        try
        {
            wanted.AddRange(GlobalizationPreferences.Languages.Where(language => !wanted.Contains(language, StringComparer.OrdinalIgnoreCase)));
        }
        catch (Exception error) when (error is COMException or InvalidCastException or TypeLoadException or NotSupportedException)
        {
        }
        return wanted.Count > 0 ? wanted : ["en"];
    }
}
