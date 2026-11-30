using Microsoft.Win32;

namespace DigisensusRecorder.App;

public static class MicrophoneAccess
{
    public const string SettingsPage = "ms-settings:privacy-microphone";

    private const string ConsentStore = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone";
    private const string DesktopApps = ConsentStore + @"\NonPackaged";

    public static bool IsAllowed =>
        !Denies(RegistryHive.LocalMachine, ConsentStore)
        && !Denies(RegistryHive.CurrentUser, ConsentStore)
        && !Denies(RegistryHive.CurrentUser, DesktopApps);

    private static bool Denies(RegistryHive hive, string path)
    {
        try
        {
            using var view = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var key = view.OpenSubKey(path);
            return string.Equals(key?.GetValue("Value") as string, "Deny", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception error) when (LoginItem.IsRegistryFailure(error))
        {
            return false;
        }
    }
}
