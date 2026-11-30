using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public partial class Sidebar : UserControl
{
    public Sidebar() => InitializeComponent();

    private LibraryViewModel Library => (LibraryViewModel)DataContext;

    private void ToggleRecording(object sender, RoutedEventArgs e) => Library.Recorder.Toggle();

    private void ShowDevices(object sender, RoutedEventArgs e)
    {
        var recorder = Library.Recorder;
        var menu = new ContextMenu { PlacementTarget = Devices, Placement = PlacementMode.Bottom };
        menu.Items.Add(new MenuItem { Header = L.T("Your microphone"), IsEnabled = false });
        foreach (var mic in recorder.Mics)
        {
            menu.Items.Add(RecordingMenu.Item(mic.Name, () => recorder.MicID = mic.Id, isChecked: mic.Id == recorder.MicID));
        }
        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem { Header = L.T("Other side"), IsEnabled = false });
        foreach (var app in recorder.Apps)
        {
            menu.Items.Add(RecordingMenu.Item(app.Name, () => recorder.Source = app.Source,
                isChecked: string.Equals(app.Source, recorder.Source, StringComparison.OrdinalIgnoreCase)));
        }
        menu.IsOpen = true;
    }

    private void PreviousMonth(object sender, RoutedEventArgs e) => Library.ShiftMonth(-1);

    private void NextMonth(object sender, RoutedEventArgs e) => Library.ShiftMonth(1);

    private void ShowToday(object sender, RoutedEventArgs e) => Library.SelectToday();

    private void ChooseDay(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is DayCellModel day) Library.Select(day.Date);
    }

    private void ToggleChip(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is FilterChipModel chip) Library.Toggle(chip);
    }

    private void ClearFilters(object sender, RoutedEventArgs e) => Library.ClearFilters();

    private void OpenSettings(object sender, RoutedEventArgs e) => Library.OpenSettings(SettingsTab.General);

    private void OpenAccount(object sender, RoutedEventArgs e) => Library.OpenAccount();
}
