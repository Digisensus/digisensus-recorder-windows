using System.Windows;
using System.Windows.Controls;

namespace DigisensusRecorder.App;

public partial class KeyBox : UserControl
{
    public static readonly DependencyProperty PasswordProperty = DependencyProperty.Register(
        nameof(Password), typeof(string), typeof(KeyBox),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (box, _) => ((KeyBox)box).Show()));

    public static readonly DependencyProperty PromptProperty = DependencyProperty.Register(
        nameof(Prompt), typeof(string), typeof(KeyBox), new PropertyMetadata("", (box, _) => ((KeyBox)box).Show()));

    public KeyBox()
    {
        SettingsStyles.Use(this);
        InitializeComponent();
        Show();
    }

    public string Password
    {
        get => (string)GetValue(PasswordProperty);
        set => SetValue(PasswordProperty, value);
    }

    public string Prompt
    {
        get => (string)GetValue(PromptProperty);
        set => SetValue(PromptProperty, value);
    }

    private void Show()
    {
        if (Box is null) return;
        var wanted = Password ?? "";
        if (Box.Password != wanted) Box.Password = wanted;
        PromptText.Text = Prompt;
        PromptText.Visibility = Box.Password.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Typed(object sender, RoutedEventArgs e)
    {
        if (Box.Password != (Password ?? "")) SetCurrentValue(PasswordProperty, Box.Password);
        PromptText.Visibility = Box.Password.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
