using System.Windows;
using System.Windows.Controls;

namespace DigisensusRecorder.App;

public partial class LicenseSettingsPane : UserControl
{
    public LicenseSettingsPane()
    {
        SettingsStyles.Use(this);
        InitializeComponent();
    }

    private void ViewLicense(object sender, RoutedEventArgs e)
    {
        if (DataContext is LicenseSettingsViewModel model && ((FrameworkElement)sender).DataContext is LicensedPackage package) model.View(package);
    }
}
