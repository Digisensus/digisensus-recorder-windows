namespace DigisensusRecorder.Core;

public static class AppLaunch
{
    public const string Hidden = "--hidden";
    public const string AfterUpdate = "--after-update";

    public static bool Has(IEnumerable<string> arguments, string argument) =>
        arguments.Contains(argument, StringComparer.OrdinalIgnoreCase);
}
