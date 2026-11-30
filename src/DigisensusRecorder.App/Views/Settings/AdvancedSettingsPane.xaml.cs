using System.Windows.Controls;

namespace DigisensusRecorder.App;

public partial class AdvancedSettingsPane : UserControl
{
    public AdvancedSettingsPane()
    {
        SettingsStyles.Use(this);
        InitializeComponent();
    }
}
