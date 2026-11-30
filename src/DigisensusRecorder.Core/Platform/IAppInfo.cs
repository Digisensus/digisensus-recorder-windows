namespace DigisensusRecorder.Core;

public interface IAppInfo
{
    string Version { get; }

    string Build { get; }

    string Distribution { get; }
}

public static class AppDistribution
{
    public const string Direct = "direct";
    public const string AppStore = "appstore";
}
