namespace DigisensusRecorder.Core;

public static class InvitePrompt
{
    public const string ShownKey = "invitePromptShown";

    public static bool IsDue(bool signedIn, ISettingsStore settings, bool invitesAreOpen = true) =>
        signedIn && invitesAreOpen && !settings.GetBool(ShownKey);

    public static void MarkShown(ISettingsStore settings) => settings.Set(ShownKey, true);
}
