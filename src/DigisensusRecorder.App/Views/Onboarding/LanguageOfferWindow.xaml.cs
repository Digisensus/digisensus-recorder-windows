using System.ComponentModel;
using System.Windows;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public partial class LanguageOfferWindow : Window
{
    private readonly RecorderModel recorder;
    private readonly AppLanguageSettings language;
    private readonly Action relaunch;

    public LanguageOfferWindow(RecorderModel recorder, AppLanguageSettings language, Action relaunch)
    {
        this.recorder = recorder;
        this.language = language;
        this.relaunch = relaunch;
        InitializeComponent();
        TextDirection.Apply(this);
        Choices.DataContext = AppLanguage.ByNativeName
            .Select(code => new LanguageChoice(code, AppLanguage.NativeName(code), code == language.InUse)).ToList();
        Choices.Chosen += Choose;
        Keep.Content = L.T("Keep {0}", AppLanguage.NativeName(language.InUse));
        recorder.PropertyChanged += RecorderChanged;
        ShowNote();
    }

    protected override void OnClosed(EventArgs e)
    {
        recorder.PropertyChanged -= RecorderChanged;
        base.OnClosed(e);
    }

    private void RecorderChanged(object? sender, PropertyChangedEventArgs change)
    {
        if (change.PropertyName == nameof(RecorderModel.IsRecording)) ShowNote();
    }

    private void ShowNote()
    {
        Note.Text = recorder.IsRecording
            ? L.T("You can switch when the recording ends.")
            : L.T("Choose a language for the app. You can change it later in Settings › General.");
        Choices.IsEnabled = !recorder.IsRecording;
        Choices.Opacity = recorder.IsRecording ? 0.5 : 1;
    }

    private void Choose(string code)
    {
        if (code == language.InUse)
        {
            Close();
            return;
        }
        language.Apply(code);
        relaunch();
    }

    private void Dismiss(object sender, RoutedEventArgs e) => Close();
}
