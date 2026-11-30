using System.Windows;

namespace DigisensusRecorder.App;

public partial class OnboardingWindow : Window
{
    private readonly OnboardingFlow flow;

    public OnboardingWindow(OnboardingFlow flow)
    {
        this.flow = flow;
        SettingsStyles.Use(this);
        WalkthroughColors.Apply(Resources);
        DataContext = flow;
        InitializeComponent();
        TextDirection.Apply(this);
        MaxWidth = SystemParameters.WorkArea.Width;
        MaxHeight = SystemParameters.WorkArea.Height;
        flow.Permissions.StartWatching();
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        WalkthroughColors.Apply(Resources);
        flow.Permissions.Refresh();
    }

    protected override void OnClosed(EventArgs e)
    {
        flow.Permissions.StopWatching();
        base.OnClosed(e);
    }

    private void Back(object sender, RoutedEventArgs e) => flow.Back();

    private void Advance(object sender, RoutedEventArgs e) => flow.Advance();
}
