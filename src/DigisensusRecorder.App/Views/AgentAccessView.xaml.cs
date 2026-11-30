using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace DigisensusRecorder.App;

public partial class AgentAccessView : UserControl
{
    private static readonly TimeSpan CopiedFor = TimeSpan.FromSeconds(1.5);

    private readonly DispatcherTimer copied = new() { Interval = CopiedFor };

    public AgentAccessView()
    {
        copied.Tick += (_, _) =>
        {
            copied.Stop();
            Connection.Copied = false;
        };
        InitializeComponent();
    }

    public AgentConnection Connection { get; } = new();

    private void Copy(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(Connection.Command);
        }
        catch (ExternalException)
        {
            return;
        }
        Connection.Copied = true;
        copied.Stop();
        copied.Start();
    }

    private void ClearActivity(object sender, RoutedEventArgs e) => (DataContext as AgentAccess)?.ClearActivity();
}
