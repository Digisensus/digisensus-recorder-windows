using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Input;
using System.Windows.Media;
using DigisensusRecorder.Audio;

namespace DigisensusRecorder.App;

public sealed class Lane : FrameworkElement
{
    private const double Step = 5;
    private const double BarWidth = 3;
    private const double UnplayedOpacity = 0.45;
    private const double EmptyOpacity = 0.25;

    public static readonly DependencyProperty PeaksProperty = DependencyProperty.Register(
        nameof(Peaks), typeof(IReadOnlyList<float>), typeof(Lane),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress), typeof(double), typeof(Lane), new FrameworkPropertyMetadata(0.0, ProgressChanged));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(Lane),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    private int drawnPlayedBars = -1;

    public event Action<double>? SeekRequested;

    public IReadOnlyList<float>? Peaks
    {
        get => (IReadOnlyList<float>?)GetValue(PeaksProperty);
        set => SetValue(PeaksProperty, value);
    }

    public double Progress
    {
        get => (double)GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    public Brush Fill
    {
        get => (Brush)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public string PositionText { get; set; } = "";

    private static int BarCount(double width) => Math.Max(1, (int)(width / Step));

    protected override void OnRender(DrawingContext drawing)
    {
        var width = ActualWidth;
        var height = ActualHeight;
        drawing.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, width, height));

        var peaks = Peaks;
        var bars = BarCount(width);
        var played = Waveform.PlayedBars(bars, Progress);
        drawnPlayedBars = played;
        if (peaks is null || peaks.Count == 0)
        {
            drawing.PushOpacity(EmptyOpacity);
            drawing.DrawRectangle(Fill, null, new Rect(0, height / 2 - 1, width, 2));
            drawing.Pop();
            return;
        }

        DrawBars(drawing, peaks, bars, 0, played, height);
        drawing.PushOpacity(UnplayedOpacity);
        DrawBars(drawing, peaks, bars, played, bars, height);
        drawing.Pop();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        CaptureMouse();
        RequestSeek(e);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (IsMouseCaptured) RequestSeek(e);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private void DrawBars(DrawingContext drawing, IReadOnlyList<float> peaks, int bars, int from, int to, double height)
    {
        for (var bar = from; bar < to; bar++)
        {
            var barHeight = Waveform.BarHeight(Waveform.BarPeak(peaks, bar, bars), height);
            drawing.DrawRoundedRectangle(Fill, null, new Rect(bar * Step, (height - barHeight) / 2, BarWidth, barHeight), 1.5, 1.5);
        }
    }

    private void RequestSeek(MouseEventArgs e)
    {
        if (ActualWidth <= 0) return;
        SeekRequested?.Invoke(Math.Clamp(e.GetPosition(this).X / ActualWidth, 0, 1));
    }

    private static void ProgressChanged(DependencyObject target, DependencyPropertyChangedEventArgs change)
    {
        var lane = (Lane)target;
        if (Waveform.PlayedBars(BarCount(lane.ActualWidth), lane.Progress) != lane.drawnPlayedBars) lane.InvalidateVisual();
    }

    private sealed class Peer(Lane lane) : FrameworkElementAutomationPeer(lane), IValueProvider
    {
        public bool IsReadOnly => true;

        public string Value => lane.PositionText;

        public void SetValue(string value)
        {
        }

        public override object? GetPattern(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.Value ? this : base.GetPattern(patternInterface);
    }
}
