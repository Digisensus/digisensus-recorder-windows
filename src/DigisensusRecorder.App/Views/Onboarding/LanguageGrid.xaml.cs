using System.Windows;
using System.Windows.Controls;

namespace DigisensusRecorder.App;

public partial class LanguageGrid : UserControl
{
    public LanguageGrid() => InitializeComponent();

    public event Action<string>? Chosen;

    private void Choose(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is LanguageChoice language) Chosen?.Invoke(language.Code);
    }
}
