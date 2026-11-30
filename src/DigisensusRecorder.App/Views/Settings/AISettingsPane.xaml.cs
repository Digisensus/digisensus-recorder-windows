using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public partial class AISettingsPane : UserControl
{
    public AISettingsPane()
    {
        SettingsStyles.Use(this);
        InitializeComponent();
    }

    private AISettingsViewModel Model => (AISettingsViewModel)DataContext;

    private void SendOnEnter(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        Model.Account.Send.Execute(null);
        e.Handled = true;
    }

    private void ShareInviteLink(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is { } window) ShareSheet.Show(window, AppPaths.AppName, Model.Account.InviteLink);
    }

    private void ConfirmDeletion(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(
            Window.GetWindow(this),
            L.T("This removes your email address and signs out every device. Recordings on this PC are not affected."),
            L.T("Delete your Digisensus account?"),
            MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);
        if (answer == MessageBoxResult.OK) Model.Account.DeleteAccount();
    }
}
