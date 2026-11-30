using System.Windows;
using System.Windows.Controls;

namespace DigisensusRecorder.App;

public partial class SettingsPage : UserControl
{
    private readonly SettingsViewModel model;

    public SettingsPage(AppServices services)
    {
        SettingsStyles.Use(this);
        model = new SettingsViewModel(services, RecorderApplication.Relaunch, Dispatcher);
        DataContext = model;
        InitializeComponent();
        IsVisibleChanged += (_, _) =>
        {
            model.IsShown = IsVisible;
            DoneButton.IsCancel = IsVisible;
        };
    }

    public event EventHandler? Closed;

    public SettingsTab Tab
    {
        get => model.Tab;
        set => model.Tab = value;
    }

    public ContentControl AgentAccessHost => AdvancedPane.AgentAccessHost;

    private void Done(object sender, RoutedEventArgs e) => Closed?.Invoke(this, EventArgs.Empty);
}
