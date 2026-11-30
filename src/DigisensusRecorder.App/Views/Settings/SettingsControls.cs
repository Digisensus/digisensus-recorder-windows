using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;

namespace DigisensusRecorder.App;

public static class SettingsStyles
{
    private static readonly Uri Source = new("/DigisensusRecorder;component/Views/Settings/SettingsStyles.xaml", UriKind.Relative);
    private static ResourceDictionary? shared;

    public static void Use(FrameworkElement element)
    {
        shared ??= new ResourceDictionary { Source = Source };
        if (!element.Resources.MergedDictionaries.Contains(shared)) element.Resources.MergedDictionaries.Add(shared);
    }
}

public sealed class DividedStack : StackPanel
{
    public static readonly DependencyProperty DividerBrushProperty = DependencyProperty.Register(
        nameof(DividerBrush), typeof(Brush), typeof(DividedStack),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly List<double> dividers = [];

    public Brush? DividerBrush
    {
        get => (Brush?)GetValue(DividerBrushProperty);
        set => SetValue(DividerBrushProperty, value);
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        var arranged = base.ArrangeOverride(arrangeSize);
        dividers.Clear();
        var offset = 0.0;
        var anyAbove = false;
        foreach (UIElement child in InternalChildren)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            if (anyAbove) dividers.Add(offset);
            anyAbove = true;
            offset += child.DesiredSize.Height;
        }
        InvalidateVisual();
        return arranged;
    }

    protected override void OnRender(DrawingContext drawing)
    {
        base.OnRender(drawing);
        if (DividerBrush is not { } brush) return;
        foreach (var offset in dividers)
        {
            drawing.DrawRectangle(brush, null, new Rect(0, Math.Round(offset), ActualWidth, 1));
        }
    }
}

public sealed class SettingsRow : ContentControl
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(SettingsRow), new PropertyMetadata(""));

    public static readonly DependencyProperty DetailProperty = DependencyProperty.Register(
        nameof(Detail), typeof(string), typeof(SettingsRow), new PropertyMetadata(""));

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string Detail
    {
        get => (string)GetValue(DetailProperty);
        set => SetValue(DetailProperty, value);
    }
}

public sealed class CreditAmount : FrameworkElement
{
    public static readonly DependencyProperty AmountProperty = DependencyProperty.Register(
        nameof(Amount), typeof(double), typeof(CreditAmount),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FontSizeProperty = TextElement.FontSizeProperty.AddOwner(typeof(CreditAmount),
        new FrameworkPropertyMetadata(13.0,
            FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FontWeightProperty = TextElement.FontWeightProperty.AddOwner(typeof(CreditAmount),
        new FrameworkPropertyMetadata(FontWeights.Normal,
            FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FontFamilyProperty = TextElement.FontFamilyProperty.AddOwner(typeof(CreditAmount),
        new FrameworkPropertyMetadata(SystemFonts.MessageFontFamily,
            FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(CreditAmount),
        new FrameworkPropertyMetadata(Brushes.Black,
            FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    private const double Gap = 2;

    public double Amount
    {
        get => (double)GetValue(AmountProperty);
        set => SetValue(AmountProperty, value);
    }

    public double FontSize
    {
        get => (double)GetValue(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }

    public FontWeight FontWeight
    {
        get => (FontWeight)GetValue(FontWeightProperty);
        set => SetValue(FontWeightProperty, value);
    }

    public FontFamily FontFamily
    {
        get => (FontFamily)GetValue(FontFamilyProperty);
        set => SetValue(FontFamilyProperty, value);
    }

    public Brush Foreground
    {
        get => (Brush)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var number = Text(Amount.ToString("N2", CultureInfo.CurrentCulture), FontWeight);
        var symbol = Text("D", FontWeights.SemiBold);
        return new Size(number.WidthIncludingTrailingWhitespace + Gap + symbol.Width, Math.Max(number.Height, symbol.Height));
    }

    protected override void OnRender(DrawingContext drawing)
    {
        var number = Text(Amount.ToString("N2", CultureInfo.CurrentCulture), FontWeight);
        var symbol = Text("D", FontWeights.SemiBold);
        drawing.DrawText(number, new Point(0, 0));
        var left = number.WidthIncludingTrailingWhitespace + Gap;
        drawing.DrawText(symbol, new Point(left, 0));
        var capTop = symbol.Baseline - symbol.Extent;
        var capHeight = symbol.Extent;
        var stroke = Math.Max(1, FontSize * 0.09);
        var reach = capHeight * 0.24;
        foreach (var across in new[] { 0.34, 0.56 })
        {
            var x = left + symbol.Width * across - stroke / 2;
            drawing.DrawRectangle(Foreground, null, new Rect(x, capTop - reach * 0.6, stroke, reach));
            drawing.DrawRectangle(Foreground, null, new Rect(x, capTop + capHeight - reach * 0.4, stroke, reach));
        }
    }

    private FormattedText Text(string text, FontWeight weight) => new(
        text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
        new Typeface(FontFamily, FontStyles.Normal, weight, FontStretches.Normal), FontSize, Foreground,
        VisualTreeHelper.GetDpi(this).PixelsPerDip);
}

public sealed class CreditBar : FrameworkElement
{
    public static readonly DependencyProperty FractionProperty = DependencyProperty.Register(
        nameof(Fraction), typeof(double), typeof(CreditBar),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(
        nameof(Track), typeof(Brush), typeof(CreditBar),
        new FrameworkPropertyMetadata(Brushes.LightGray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(CreditBar),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Fraction
    {
        get => (double)GetValue(FractionProperty);
        set => SetValue(FractionProperty, value);
    }

    public Brush Track
    {
        get => (Brush)GetValue(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    public Brush Fill
    {
        get => (Brush)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    protected override void OnRender(DrawingContext drawing)
    {
        var radius = ActualHeight / 2;
        drawing.DrawRoundedRectangle(Track, null, new Rect(0, 0, ActualWidth, ActualHeight), radius, radius);
        var filled = ActualWidth * Math.Clamp(Fraction, 0, 1);
        if (filled >= ActualHeight) drawing.DrawRoundedRectangle(Fill, null, new Rect(0, 0, filled, ActualHeight), radius, radius);
    }
}

public sealed class IsValue : IValueConverter
{
    public static bool Matches(object? value, object? wanted) =>
        Equals(value, wanted) || (wanted is string text && System.Convert.ToString(value, CultureInfo.InvariantCulture) == text);

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Matches(value, parameter);

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? parameter : Binding.DoNothing;
}

public sealed class ShownIfValue : IValueConverter
{
    public bool Inverted { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        IsValue.Matches(value, parameter) != Inverted ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => DependencyProperty.UnsetValue;
}
