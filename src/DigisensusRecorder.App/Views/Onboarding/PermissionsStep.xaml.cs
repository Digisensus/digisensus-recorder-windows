using System.Windows;
using System.Windows.Controls;

namespace DigisensusRecorder.App;

public partial class PermissionsStep : UserControl
{
    public PermissionsStep()
    {
        SettingsStyles.Use(this);
        InitializeComponent();
    }

    private OnboardingFlow? Flow => DataContext as OnboardingFlow;

    private void OpenMicrophoneSettings(object sender, RoutedEventArgs e) => Flow?.Permissions.OpenSettings(Permissions.Kind.Microphone);

    private void RunTest(object sender, RoutedEventArgs e) => _ = Flow?.Recorder.RunAudioTestAsync();
}
