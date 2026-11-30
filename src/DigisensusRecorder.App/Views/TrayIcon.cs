using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using DigisensusRecorder.Core;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace DigisensusRecorder.App;

public sealed class TrayIcon : INotifier, IDisposable
{
    private readonly RecorderModel recorder;
    private readonly MessageCenter messages;
    private readonly IUpdateController updates;
    private readonly Forms.NotifyIcon icon;
    private readonly Drawing.Icon plain;
    private readonly Action showPanel;
    private readonly Action openApp;
    private readonly Action openMessages;
    private readonly Action quit;
    private readonly Forms.ContextMenuStrip menu;
    private readonly DispatcherTimer pulse = new();
    private IReadOnlyList<Drawing.Icon> frames = [];
    private int frame;
    private int direction = 1;
    private Action? openNotification;

    private const int PulseSteps = 6;
    private const float FaintestDot = 0.25f;
    private const float SmallestDot = 0.75f;
    private static readonly TimeSpan RecordingBeat = TimeSpan.FromSeconds(0.6);
    private static readonly TimeSpan ArmedBeat = TimeSpan.FromSeconds(1.1);

    public TrayIcon(RecorderModel recorder, MessageCenter messages, IUpdateController updates, Action showPanel, Action openApp, Action openMessages, Action quit)
    {
        this.recorder = recorder;
        this.messages = messages;
        this.updates = updates;
        this.showPanel = showPanel;
        this.openApp = openApp;
        this.openMessages = openMessages;
        this.quit = quit;

        using var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/AppIcon.ico")).Stream;
        plain = new Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);
        menu = new Forms.ContextMenuStrip { RightToLeft = TextDirection.IsRightToLeft ? Forms.RightToLeft.Yes : Forms.RightToLeft.No };
        menu.Opening += (_, opening) =>
        {
            FillMenu();
            opening.Cancel = false;
        };
        icon = new Forms.NotifyIcon { Icon = plain, Text = AppPaths.AppName, ContextMenuStrip = menu, Visible = true };
        icon.MouseUp += (_, click) =>
        {
            if (click.Button == Forms.MouseButtons.Left) showPanel();
        };
        icon.BalloonTipClicked += (_, _) => openNotification?.Invoke();
        pulse.Tick += (_, _) => ShowNextFrame();
        recorder.PropertyChanged += Update;
        ShowState();
    }

    public void Notify(string title, string body, Action? opened = null) =>
        Application.Current.Dispatcher.BeginInvoke(() =>
        {
            openNotification = opened;
            icon.ShowBalloonTip(0, title, body, Forms.ToolTipIcon.None);
        });

    public void Dispose()
    {
        recorder.PropertyChanged -= Update;
        pulse.Stop();
        icon.Visible = false;
        icon.Dispose();
        menu.Dispose();
        Forget(frames);
        plain.Dispose();
    }

    private void FillMenu()
    {
        var shownBefore = menu.Items.Cast<Forms.ToolStripItem>().ToList();
        menu.Items.Clear();
        foreach (var item in shownBefore) item.Dispose();
        menu.Items.Add(new Forms.ToolStripMenuItem(L.T("Open Digisensus Recorder"), null, (_, _) => openApp()));
        if (messages.Messages.Count > 0)
        {
            var unread = messages.UnreadCount;
            menu.Items.Add(new Forms.ToolStripMenuItem(unread > 0 ? L.T("Messages ({0} new)", unread) : L.T("Messages"), null, (_, _) => openMessages()));
        }
        if (updates.IsEnabled)
        {
            var title = updates.Pending?.IsReady == true ? L.T("Restart to Update") : L.T("Check for Updates…");
            var update = new Forms.ToolStripMenuItem(title, null, (_, _) => updates.InstallNow());
            if (updates.RestartWaitsForRecording)
            {
                update.Enabled = false;
                update.ToolTipText = L.T("Updates wait until the recording ends");
            }
            menu.Items.Add(update);
        }
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(new Forms.ToolStripMenuItem(L.T("Quit Digisensus Recorder"), null, (_, _) => quit()));
    }

    private void Update(object? sender, PropertyChangedEventArgs change)
    {
        if (change.PropertyName is nameof(RecorderModel.IsRecording) or nameof(RecorderModel.AutoRecord)) ShowState();
    }

    private void ShowState()
    {
        var state = recorder.IsRecording ? L.T("Recording") : recorder.AutoRecord ? L.T("Auto-record on") : null;
        icon.Text = state is null ? AppPaths.AppName : $"{AppPaths.AppName}, {state}";
        var dot = recorder.IsRecording ? Drawing.Color.FromArgb(0xD6, 0x34, 0x2C)
            : recorder.AutoRecord ? Drawing.Color.FromArgb(0x2F, 0x6B, 0xD8) : (Drawing.Color?)null;
        var previous = frames;
        pulse.Stop();
        frame = 0;
        direction = 1;
        var pulses = dot is not null && SystemParameters.ClientAreaAnimation;
        frames = dot is { } color
            ? [.. Enumerable.Range(0, pulses ? PulseSteps : 1).Select(step => WithDot(color, pulses ? step / (PulseSteps - 1f) : 0))]
            : [];
        icon.Icon = frames.Count > 0 ? frames[0] : plain;
        Forget(previous);
        if (!pulses) return;
        pulse.Interval = (recorder.IsRecording ? RecordingBeat : ArmedBeat) / (PulseSteps - 1);
        pulse.Start();
    }

    private void ShowNextFrame()
    {
        if (frames.Count < 2) return;
        if (frame + direction < 0 || frame + direction >= frames.Count) direction = -direction;
        frame += direction;
        icon.Icon = frames[frame];
    }

    private static void Forget(IReadOnlyList<Drawing.Icon> icons)
    {
        foreach (var gone in icons) gone.Dispose();
    }

    private Drawing.Icon WithDot(Drawing.Color color, float faded)
    {
        var size = plain.Size;
        using var bitmap = new Drawing.Bitmap(size.Width, size.Height);
        using (var graphics = Drawing.Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            graphics.DrawIcon(plain, new Drawing.Rectangle(Drawing.Point.Empty, size));
            var full = size.Width * 0.44f;
            var corner = size.Width - full;
            var diameter = full * (1 - (1 - SmallestDot) * faded);
            var inset = (full - diameter) / 2;
            var strength = (int)MathF.Round(255 * (1 - (1 - FaintestDot) * faded));
            using var rim = new Drawing.SolidBrush(Drawing.Color.White);
            using var fill = new Drawing.SolidBrush(Drawing.Color.FromArgb(strength, color));
            graphics.FillEllipse(rim, corner - 1, corner - 1, full + 1, full + 1);
            graphics.FillEllipse(fill, corner + inset, corner + inset, diameter, diameter);
        }
        var handle = bitmap.GetHicon();
        try
        {
            using var temporary = Drawing.Icon.FromHandle(handle);
            return (Drawing.Icon)temporary.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint handle);
}
