using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public partial class SubmissionSettingsPane : UserControl
{
    public SubmissionSettingsPane()
    {
        SettingsStyles.Use(this);
        InitializeComponent();
        IsVisibleChanged += (_, _) => Model?.CommitEndpoint();
    }

    private SubmissionSettingsViewModel? Model => DataContext as SubmissionSettingsViewModel;

    private void CommitEndpoint(object sender, KeyboardFocusChangedEventArgs e) => Model?.CommitEndpoint();

    private void CommitEndpointOnEnter(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Model?.CommitEndpoint();
    }

    private void InsertCallTime(object sender, RoutedEventArgs e) => Insert(SubmissionPayload.CallTimestamp);

    private void InsertAppName(object sender, RoutedEventArgs e) => Insert(SubmissionPayload.AppName);

    private void Insert(string placeholder)
    {
        var end = Math.Min(Payload.SelectionStart, Payload.Text.Length) + placeholder.Length;
        Payload.SelectedText = placeholder;
        Payload.CaretIndex = end;
        Payload.SelectionLength = 0;
        Payload.Focus();
    }
}
