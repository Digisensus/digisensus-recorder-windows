using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DigisensusRecorder.App;

public partial class OwnServiceSection : UserControl
{
    public OwnServiceSection()
    {
        SettingsStyles.Use(this);
        InitializeComponent();
    }

    private OwnServiceViewModel? Model => DataContext as OwnServiceViewModel;

    private void CommitServer(object sender, KeyboardFocusChangedEventArgs e) => Model?.CommitServer();

    private void CommitServerOnEnter(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Model?.CommitServer();
    }

    private void TestConnection(object sender, RoutedEventArgs e) => Model?.TestConnection();
}
