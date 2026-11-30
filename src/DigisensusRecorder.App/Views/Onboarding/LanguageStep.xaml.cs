using System.Windows.Controls;

namespace DigisensusRecorder.App;

public partial class LanguageStep : UserControl
{
    public LanguageStep()
    {
        InitializeComponent();
        Choices.Chosen += code => (DataContext as OnboardingFlow)?.ChooseLanguage(code);
    }
}
