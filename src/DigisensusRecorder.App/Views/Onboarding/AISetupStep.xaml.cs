using System.Windows;
using System.Windows.Controls;

namespace DigisensusRecorder.App;

public partial class AISetupStep : UserControl
{
    public AISetupStep()
    {
        SettingsStyles.Use(this);
        InitializeComponent();
    }

    private void TestConnection(object sender, RoutedEventArgs e) => (DataContext as OnboardingFlow)?.TestConnection();
}
