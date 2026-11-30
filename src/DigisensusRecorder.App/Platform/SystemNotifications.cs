using Microsoft.Win32;

namespace DigisensusRecorder.App;

public static class SystemNotifications
{
    private const string Switch = @"Software\Microsoft\Windows\CurrentVersion\PushNotifications";

    public static bool AreOn
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(Switch);
                return key?.GetValue("ToastEnabled") is not int enabled || enabled != 0;
            }
            catch (Exception error) when (error is System.Security.SecurityException or UnauthorizedAccessException or IOException)
            {
                return true;
            }
        }
    }
}
