namespace DigisensusRecorder.App;

public static class AppPaths
{
    public const string AppName = "Digisensus Recorder";

    public static string Recordings { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), AppName);

    public static string Data { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName);

    public static string Settings => Path.Combine(Data, "settings.json");

    public static string Secrets => Path.Combine(Data, "secrets.bin");

    public static string Log => Path.Combine(Data, Core.FileLog.FileName);
}
