namespace DigisensusRecorder.Core;

public sealed record AppImageRun(string Image, string Mount)
{
    public static AppImageRun? Current { get; } = OperatingSystem.IsLinux()
        ? From(Environment.GetEnvironmentVariable("APPIMAGE"), Environment.GetEnvironmentVariable("APPDIR"), AppContext.BaseDirectory)
        : null;

    public static AppImageRun? From(string? image, string? mount, string programFolder)
    {
        if (image is not { Length: > 0 } || mount is not { Length: > 0 }) return null;
        if (!Path.IsPathRooted(image) || !Path.IsPathRooted(mount)) return null;
        if (!IsInside(programFolder, mount) && !IsInside(programFolder, Resolved(mount))) return null;
        return File.Exists(image) ? new AppImageRun(image, mount) : null;
    }

    private static bool IsInside(string path, string folder) =>
        WithSeparator(Path.GetFullPath(path)).StartsWith(WithSeparator(Path.GetFullPath(folder)), StringComparison.Ordinal);

    private static string WithSeparator(string folder) => Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar;

    private static string Resolved(string folder)
    {
        try
        {
            return Directory.ResolveLinkTarget(folder, returnFinalTarget: true)?.FullName ?? folder;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return folder;
        }
    }
}
