using System.Windows;
using System.Windows.Controls;

namespace DigisensusRecorder.App;

public partial class PermissionStatus : UserControl
{
    private readonly Permissions permissions;
    private Window? host;

    public PermissionStatus(Permissions permissions)
    {
        this.permissions = permissions;
        DataContext = permissions;
        InitializeComponent();
        Loaded += (_, _) => Watch(Window.GetWindow(this));
        Unloaded += (_, _) => Watch(null);
    }

    private void Watch(Window? window)
    {
        if (host is not null) host.Activated -= Refresh;
        host = window;
        if (host is not null) host.Activated += Refresh;
        permissions.Refresh();
    }

    private void Refresh(object? sender, EventArgs e) => permissions.Refresh();

    private void Fix(object sender, RoutedEventArgs e) => permissions.FixMissing();
}
