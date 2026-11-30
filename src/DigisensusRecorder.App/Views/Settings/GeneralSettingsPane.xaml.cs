using System.Windows.Controls;

namespace DigisensusRecorder.App;

public partial class GeneralSettingsPane : UserControl
{
    public GeneralSettingsPane()
    {
        SettingsStyles.Use(this);
        InitializeComponent();
    }
}
