using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using DigisensusRecorder.Core;
using Microsoft.Win32;

namespace DigisensusRecorder.App;

public sealed class WindowsAppInfo : IAppInfo
{
    public const string WindowsDirect = "windows-direct";
    public const string WindowsStore = "windows-store";

    private const string AppKey = @"Software\Digisensus\Recorder";
    private const string SourceValue = "InstallSource";
    private const int NoPackage = 15700;

    public string Version { get; } = AssemblyVersion().ToString(3);

    public string Build { get; } = Math.Max(1, AssemblyVersion().Revision).ToString(CultureInfo.InvariantCulture);

    public string Distribution { get; } = IsPackaged()
        ? WindowsStore
        : InstallSource.Distribution(WindowsDirect, "windows", IsInstalled ? WrittenSource() : null, [InstallSource.Winget]);

    public bool ComesFromStore => Distribution == WindowsStore;

    public string UpdatePublicKey { get; } = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(attribute => attribute.Key == "UpdatePublicKey")?.Value ?? "";

    public static string OperatingSystem => $"Windows {Environment.OSVersion.Version.ToString(3)}";

    public static string Architecture => RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64 ? "arm64" : "x64";

    public static string? InstallFolder => Path.GetDirectoryName(Environment.ProcessPath);

    public static bool IsInstalled => InstallFolder is { } folder && File.Exists(Path.Combine(folder, "Uninstall.exe"));

    private static string? WrittenSource()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(AppKey);
            return key?.GetValue(SourceValue) as string;
        }
        catch (Exception error) when (LoginItem.IsRegistryFailure(error))
        {
            return null;
        }
    }

    private static Version AssemblyVersion() => Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 1, 0, 1);

    private static bool IsPackaged()
    {
        try
        {
            var length = 0;
            return GetCurrentPackageFullName(ref length, 0) != NoPackage;
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern int GetCurrentPackageFullName(ref int length, nint name);
}
