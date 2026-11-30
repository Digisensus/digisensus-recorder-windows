using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public partial class EmailSignIn : UserControl
{
    public static readonly DependencyProperty ShowsHeadingProperty = DependencyProperty.Register(
        nameof(ShowsHeading), typeof(bool), typeof(EmailSignIn), new PropertyMetadata(false, (control, _) => ((EmailSignIn)control).PlaceFields()));

    public static readonly DependencyProperty IsStackedProperty = DependencyProperty.Register(
        nameof(IsStacked), typeof(bool), typeof(EmailSignIn), new PropertyMetadata(false, (control, _) => ((EmailSignIn)control).PlaceFields()));

    private const double Gap = 10;
    private const double InviteWidth = 170;

    private AccountViewModel? account;

    public EmailSignIn()
    {
        SettingsStyles.Use(this);
        InitializeComponent();
        PlaceFields();
        DataContextChanged += (_, _) => Attach();
        Unloaded += (_, _) => Detach();
        Loaded += (_, _) => Attach();
    }

    public bool ShowsHeading
    {
        get => (bool)GetValue(ShowsHeadingProperty);
        set => SetValue(ShowsHeadingProperty, value);
    }

    public bool IsStacked
    {
        get => (bool)GetValue(IsStackedProperty);
        set => SetValue(IsStackedProperty, value);
    }

    public bool FocusFirst()
    {
        if (account is null) return false;
        if (account.IsSigningIn) return Email.Focus();
        if (account.IsWaiting) return ResendButton.Focus();
        return false;
    }

    private void PlaceFields()
    {
        Heading.Visibility = ShowsHeading ? Visibility.Visible : Visibility.Collapsed;
        Grid.SetColumnSpan(EmailField, IsStacked ? 3 : 1);
        Grid.SetRow(InviteField, IsStacked ? 1 : 0);
        Grid.SetColumn(InviteField, IsStacked ? 0 : 1);
        Grid.SetColumnSpan(InviteField, IsStacked ? 2 : 1);
        InviteField.Width = IsStacked ? double.NaN : InviteWidth;
        InviteField.Margin = IsStacked ? new Thickness(0, Gap, 0, 0) : new Thickness(Gap, 0, 0, 0);
        Grid.SetRow(SendButton, IsStacked ? 1 : 0);
        Grid.SetColumn(SendButton, 2);
        SendButton.Margin = IsStacked ? new Thickness(Gap, Gap, 0, 0) : new Thickness(Gap, 0, 0, 0);
    }

    private void Attach()
    {
        Detach();
        account = DataContext as AccountViewModel;
        if (account is null) return;
        account.PropertyChanged += AccountChanged;
        ShowTermsAcceptance();
    }

    private void Detach()
    {
        if (account is not null) account.PropertyChanged -= AccountChanged;
        account = null;
    }

    private void AccountChanged(object? sender, PropertyChangedEventArgs change) => ShowTermsAcceptance();

    private void ShowTermsAcceptance()
    {
        if (account is null) return;
        var text = account.HasInviteCode
            ? L.T("I accept the [Terms of Service]({0}) and the [Referral Program Terms]({1}).", account.TermsLink, account.ReferralTermsLink)
            : L.T("I accept the [Terms of Service]({0}).", account.TermsLink);
        if (text == (string?)TermsAcceptance.Tag) return;
        TermsAcceptance.Tag = text;
        LinkText.Show(TermsAcceptance, text, account.OpenLink);
        AutomationProperties.SetName(Accept, LinkText.Plain(text));
    }

    private void SendOnEnter(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        account?.Send.Execute(null);
        e.Handled = true;
    }
}
