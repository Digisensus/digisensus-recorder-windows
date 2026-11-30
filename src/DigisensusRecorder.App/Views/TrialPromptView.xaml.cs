using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace DigisensusRecorder.App;

public partial class TrialPromptView : UserControl
{
    private TrialPromptViewModel? model;

    public TrialPromptView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach();
    }

    public void FocusFirst()
    {
        if (model is not { IsOpen: true } || !IsVisible) return;
        var focused = model.Page switch
        {
            TrialPromptPage.Languages => LanguagesBack.Focus(),
            TrialPromptPage.SignIn => SignIn.FocusFirst() || SignInBack.Focus(),
            _ => (model.OffersTheCalls ? StartButton : SignInButton).Focus(),
        };
        if (!focused) MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }

    private void Attach()
    {
        if (model is not null)
        {
            model.PropertyChanged -= ModelChanged;
            model.FocusWanted -= FocusLater;
        }
        model = DataContext as TrialPromptViewModel;
        if (model is null) return;
        model.PropertyChanged += ModelChanged;
        model.FocusWanted += FocusLater;
        ShowTerms();
    }

    private void ModelChanged(object? sender, PropertyChangedEventArgs change) => ShowTerms();

    private void FocusLater() => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, FocusFirst);

    private void ShowTerms()
    {
        if (model is null) return;
        var text = model.TermsNotice;
        if (text == (string?)Terms.Tag) return;
        Terms.Tag = text;
        LinkText.Show(Terms, text, model.OpenLink);
    }

    private void Start(object sender, RoutedEventArgs e) => model?.Start();

    private void ShowSignIn(object sender, RoutedEventArgs e) => model?.ShowSignIn();

    private void ShowLanguages(object sender, RoutedEventArgs e) => model?.ShowLanguages();

    private void Back(object sender, RoutedEventArgs e) => model?.Back();

    private void Leave(object sender, RoutedEventArgs e) => model?.Leave();
}
