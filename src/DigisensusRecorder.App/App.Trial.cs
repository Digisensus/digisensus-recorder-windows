using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public partial class RecorderApplication
{
    private TrialPrompt? promptOpenedFor;

    private void WatchFreeCalls()
    {
        if (services is null) return;
        var library = services.Library;
        library.Account.Changed += () => Dispatcher.BeginInvoke(() => PromptForFreeCalls());
        library.TranscribedWithAccount += _ => Dispatcher.BeginInvoke(SuggestInvitingSoon);
        library.Changed += () => Dispatcher.BeginInvoke(LibraryChanged);
        PromptForFreeCalls();
    }

    private bool IsOnboarding =>
        onboardingWindow is { IsVisible: true } || services?.Settings.GetBool(OnboardingFlow.DoneKey) != true;

    private void PromptForFreeCalls(string? saved = null)
    {
        if (services is null) return;
        services.Library.PromptForFreeCalls(services.Recorder.IsRecording, IsOnboarding, saved);
    }

    private void LibraryChanged()
    {
        if (services is null) return;
        var prompt = services.Library.TrialPrompt;
        var asked = prompt is { IsAutomatic: false } && !ReferenceEquals(prompt, promptOpenedFor);
        promptOpenedFor = prompt;
        if (asked) ShowFreeCallsPrompt();
    }

    private void ShowFreeCallsPrompt()
    {
        if (onboardingWindow is not { IsVisible: true }) OpenMainWindow();
    }

    private void SuggestInvitingSoon() => _ = SuggestInviting();

    private async Task SuggestInviting()
    {
        if (services is null) return;
        var account = services.Account;
        if (!InvitePrompt.IsDue(account.IsSignedIn, Settings)) return;
        await account.RefreshReferralAsync();
        if (!InvitePrompt.IsDue(account.IsSignedIn, Settings, account.InvitesAreOpen)) return;
        InvitePrompt.MarkShown(Settings);
        banner.Show(new Banner(Glyph.Invite, "Accent", L.T("Like the transcript?"), L.T("Invite a friend: you both get free credit."),
            L.T("Invite"), () => OpenSettings(SettingsTab.AI)) { DetailLines = 2 }, 12);
    }
}
