using System.Collections.Specialized;
using System.Windows;
using System.Windows.Media;

namespace DigisensusRecorder.App;

public sealed class LevelBars : FrameworkElement
{
    public static readonly DependencyProperty LevelsProperty = DependencyProperty.Register(
        nameof(Levels), typeof(IEnumerable<float>), typeof(LevelBars),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, LevelsChanged));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(LevelBars), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FadeProperty = DependencyProperty.Register(
        nameof(Fade), typeof(bool), typeof(LevelBars), new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaxBarHeightProperty = DependencyProperty.Register(
        nameof(MaxBarHeight), typeof(double), typeof(LevelBars), new FrameworkPropertyMetadata(32.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public IEnumerable<float>? Levels
    {
        get => (IEnumerable<float>?)GetValue(LevelsProperty);
        set => SetValue(LevelsProperty, value);
    }

    public Brush Fill
    {
        get => (Brush)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public bool Fade
    {
        get => (bool)GetValue(FadeProperty);
        set => SetValue(FadeProperty, value);
    }

    public double MaxBarHeight
    {
        get => (double)GetValue(MaxBarHeightProperty);
        set => SetValue(MaxBarHeightProperty, value);
    }

    public static float Loudness(float level) =>
        level > 0 ? MathF.Min(1, MathF.Max(0, (20 * MathF.Log10(level) + 50) / 50)) : 0;

    protected override void OnRender(DrawingContext drawing)
    {
        const double step = 5;
        var count = Math.Min(RecorderModel.HistoryLength, (int)(ActualWidth / step));
        var all = Levels?.ToList() ?? [];
        var shown = all.Skip(Math.Max(0, all.Count - count)).ToList();
        var start = ActualWidth - shown.Count * step;
        for (var offset = 0; offset < shown.Count; offset++)
        {
            var height = Math.Max(2, Loudness(shown[offset]) * Math.Min(MaxBarHeight, ActualHeight));
            var age = offset / (double)Math.Max(1, count - 1);
            drawing.PushOpacity(Fade ? 0.25 + 0.75 * age : 1);
            drawing.DrawRoundedRectangle(Fill, null, new Rect(start + offset * step, (ActualHeight - height) / 2, 3, height), 1.5, 1.5);
            drawing.Pop();
        }
    }

    private static void LevelsChanged(DependencyObject target, DependencyPropertyChangedEventArgs change)
    {
        var bars = (LevelBars)target;
        if (change.OldValue is INotifyCollectionChanged old) old.CollectionChanged -= bars.Redraw;
        if (change.NewValue is INotifyCollectionChanged current) current.CollectionChanged += bars.Redraw;
    }

    private void Redraw(object? sender, NotifyCollectionChangedEventArgs change) => InvalidateVisual();
}
