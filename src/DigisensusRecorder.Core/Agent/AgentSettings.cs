namespace DigisensusRecorder.Core;

public sealed class AgentSettings(ISettingsStore settings)
{
    public const string AccessKey = "agentAccess";
    public const string ReadArchiveKey = "agentReadArchive";
    public const string ControlRecordingKey = "agentControlRecording";

    public bool IsEnabled
    {
        get => settings.GetBool(AccessKey);
        set => settings.Set(AccessKey, value);
    }

    public bool CanReadArchive
    {
        get => settings.GetOptionalBool(ReadArchiveKey) ?? true;
        set => settings.Set(ReadArchiveKey, value);
    }

    public bool CanControlRecording
    {
        get => settings.GetBool(ControlRecordingKey);
        set => settings.Set(ControlRecordingKey, value);
    }
}
