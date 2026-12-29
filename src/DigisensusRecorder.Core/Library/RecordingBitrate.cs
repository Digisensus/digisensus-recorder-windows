namespace DigisensusRecorder.Core;

public static class RecordingBitrate
{
    public const string Key = "recordingBitrate";
    public const int Standard = 64;

    public static IReadOnlyList<int> Choices { get; } = [32, 64, 128, 256];

    public static int Chosen(ISettingsStore settings) =>
        settings.GetInteger(Key) is { } stored && Choices.Contains((int)stored) ? (int)stored : Standard;

    public static void Choose(int kilobits, ISettingsStore settings) => settings.Set(Key, (long)kilobits);

    public static int MegabytesPerHour(int kilobits) =>
        (int)Math.Round(kilobits * 3600 / 8.0 / 1000, MidpointRounding.AwayFromZero);
}
