using Microsoft.Win32;

namespace DigisensusRecorder.App;

public static class LoginItem
{
    public const string Argument = "--launched-at-login";

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovalKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    public static bool IsEnabled
    {
        get
        {
            try
            {
                using var run = Registry.CurrentUser.OpenSubKey(RunKey);
                if (run?.GetValue(AppPaths.AppName) is not string command) return false;
                if (!command.Contains(ExecutablePath, StringComparison.OrdinalIgnoreCase)) return false;
                using var approval = Registry.CurrentUser.OpenSubKey(ApprovalKey);
                return approval?.GetValue(AppPaths.AppName) is not byte[] { Length: > 0 } state || state[0] % 2 == 0;
            }
            catch (Exception error) when (IsRegistryFailure(error))
            {
                return false;
            }
        }
    }

    public static bool WasUsed(IEnumerable<string> arguments) => arguments.Contains(Argument, StringComparer.OrdinalIgnoreCase);

    public static void Set(bool enabled)
    {
        using var run = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled)
        {
            run.SetValue(AppPaths.AppName, $"\"{ExecutablePath}\" {Argument}");
            using var approval = Registry.CurrentUser.OpenSubKey(ApprovalKey, writable: true);
            approval?.DeleteValue(AppPaths.AppName, throwOnMissingValue: false);
        }
        else
        {
            run.DeleteValue(AppPaths.AppName, throwOnMissingValue: false);
        }
    }

    public static bool IsRegistryFailure(Exception error) =>
        error is System.Security.SecurityException or UnauthorizedAccessException or IOException;

    private static string ExecutablePath => Environment.ProcessPath ?? "";
}
