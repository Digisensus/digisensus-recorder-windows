using System.ComponentModel;
using System.Diagnostics;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public partial class RecorderApplication
{
    private OnboardingWindow? onboardingWindow;
    private OnboardingFlow? onboardingFlow;
    private bool relaunching;

    public static void Relaunch() => (Current as RecorderApplication)?.RelaunchNow();

    public void ShowOnboarding()
    {
        if (services is null) return;
        if (onboardingWindow is { } open)
        {
            open.Activate();
            return;
        }
        var flow = new OnboardingFlow(services, Relaunch, Dispatcher);
        if (services.Settings.GetBool(OnboardingFlow.DoneKey)) flow.KeepCurrentSettings();
        flow.Finish = FinishOnboarding;
        var shown = new OnboardingWindow(flow);
        shown.Closed += (_, _) =>
        {
            flow.Dispose();
            if (onboardingWindow != shown) return;
            onboardingWindow = null;
            onboardingFlow = null;
        };
        onboardingFlow = flow;
        onboardingWindow = shown;
        shown.Show();
    }

    private void ShowFirstWindow(IReadOnlyList<string> arguments)
    {
        if (services is null || window is null) return;
        if (OnboardingFlow.IsDue(services.Settings))
        {
            ShowOnboarding();
            return;
        }
        if (AppLaunch.Has(arguments, AppLaunch.AfterUpdate))
        {
            RestoreWindowAfterUpdate();
            return;
        }
        if (StartsHidden(arguments)) return;
        var offersLanguage = LanguageOffer.IsDue(services.Settings, services.Language.Chosen);
        window.IsOfferingLanguage = offersLanguage;
        OpenMainWindow();
        if (offersLanguage) Dispatcher.BeginInvoke(OfferLanguage);
    }

    private void OfferLanguage()
    {
        if (services is null || window is null) return;
        new LanguageOfferWindow(services.Recorder, services.Language, Relaunch) { Owner = window }.ShowDialog();
        LanguageOffer.MarkMade(services.Settings);
        window.IsOfferingLanguage = false;
    }

    private void FinishOnboarding()
    {
        if (services is null || onboardingFlow is not { } flow) return;
        OnboardingSetup.Apply(flow, services.Recorder, services.Settings);
        onboardingWindow?.Close();
        OpenMainWindow();
        PromptForFreeCalls();
    }

    private void RelaunchNow()
    {
        if (relaunching || Environment.ProcessPath is not { } path) return;
        relaunching = true;
        try
        {
            onlyCopy?.Dispose();
            onlyCopy = null;
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = false })?.Dispose();
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or ApplicationException or IOException)
        {
            relaunching = false;
            services?.Log.Write($"relaunch failed: {Core.Log.Describe(error)}");
            return;
        }
        Quit();
    }
}
