namespace DigisensusRecorder.Core;

public sealed class UsageStatistics(
    ISettingsStore settings, AppVersion appVersion, IMachineDescription machine, AppLanguageSettings language)
{
    public const string SharingKey = "shareUsageStatistics";

    public bool IsShared => settings.GetOptionalBool(SharingKey) ?? true;

    public void Tag(HttpRequestMessage request, bool launch)
    {
        appVersion.Tag(request, withDevice: IsShared);
        if (!IsShared) return;
        if (launch) request.SetHeader("X-App-Launch", "1");
        if (machine.MachineModel is { } model) request.SetHeader("X-App-Model", model);
        if (machine.ProcessorName is { } chip) request.SetHeader("X-App-Chip", chip);
        if (machine.OperatingSystem is { } system) request.SetHeader("X-App-OS", system);
        if (language.SystemLanguageCode is { } spoken) request.SetHeader("X-App-Language", spoken);
        request.SetHeader("X-App-UI-Language", language.InUse);
        var service = AIServiceExtensions.FromRawValue(settings.GetString(AISettings.ServiceKey)) ?? AIService.Digisensus;
        request.SetHeader("X-AI-Service", service.RawValue());
        if (service != AIService.Own) return;
        if (KnownPreset(settings.GetString(AISettings.TranscriptionPresetKey)) is { } transcription)
        {
            request.SetHeader("X-AI-Transcription", transcription);
        }
        if (KnownPreset(settings.GetString(AISettings.SummaryPresetKey)) is { } summary)
        {
            request.SetHeader("X-AI-Summary", summary);
        }
    }

    private static string? KnownPreset(string? id) => AIPreset.Named(id)?.Id;
}
