namespace DigisensusRecorder.Core;

public sealed record TrialPrompt(long? RecordingID = null, bool IsAutomatic = false);

public static class TrialOffer
{
    public const string DismissedKey = "trialOfferDismissed";
    public const string EndDismissedKey = "trialEndDismissed";

    public static string Lead => L.T("Try it on your first 3 calls. No sign-up, no email.");

    public static string Privacy => L.T("Private: your recording is deleted as soon as the transcript is ready. It is never used to train AI models, never sold and never used for advertising. Servers in the EU.");

    public static bool IsDue(bool offered, int callsWaiting, bool isRecording, bool isOnboarding, ISettingsStore settings) =>
        offered && callsWaiting > 0 && !isRecording && !isOnboarding && !settings.GetBool(DismissedKey);

    public static bool EndIsDue(bool ended, bool isRecording, bool isOnboarding, ISettingsStore settings) =>
        ended && !isRecording && !isOnboarding && !settings.GetBool(EndDismissedKey);

    public static void MarkDismissed(bool afterTheEnd, ISettingsStore settings) =>
        settings.Set(afterTheEnd ? EndDismissedKey : DismissedKey, true);
}
