using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace DigisensusRecorder.App;

public sealed class FlowLayout : Panel
{
    public static readonly DependencyProperty SpacingProperty = DependencyProperty.Register(
        nameof(Spacing), typeof(double), typeof(FlowLayout),
        new FrameworkPropertyMetadata(6.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty IsCenteredProperty = DependencyProperty.Register(
        nameof(IsCentered), typeof(bool), typeof(FlowLayout),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsArrange));

    private sealed class Row
    {
        public List<UIElement> Items { get; } = [];

        public double Width { get; set; }

        public double Height { get; set; }
    }

    public double Spacing
    {
        get => (double)GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    public bool IsCentered
    {
        get => (bool)GetValue(IsCenteredProperty);
        set => SetValue(IsCenteredProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (UIElement child in InternalChildren) child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var rows = Rows(availableSize.Width);
        var width = rows.Count == 0 ? 0 : rows.Max(row => row.Width);
        var height = rows.Sum(row => row.Height) + Spacing * Math.Max(0, rows.Count - 1);
        return new Size(double.IsInfinity(availableSize.Width) ? width : Math.Min(width, availableSize.Width), height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var y = 0.0;
        foreach (var row in Rows(finalSize.Width))
        {
            var x = IsCentered ? Math.Max(0, (finalSize.Width - row.Width) / 2) : 0;
            foreach (var item in row.Items)
            {
                var size = item.DesiredSize;
                item.Arrange(new Rect(x, y + (row.Height - size.Height) / 2, size.Width, size.Height));
                x += size.Width + Spacing;
            }
            y += row.Height + Spacing;
        }
        return finalSize;
    }

    private List<Row> Rows(double width)
    {
        var rows = new List<Row> { new() };
        foreach (UIElement child in InternalChildren)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            var size = child.DesiredSize;
            var row = rows[^1];
            if (row.Items.Count > 0 && row.Width + Spacing + size.Width > width)
            {
                row = new Row();
                rows.Add(row);
            }
            row.Width += row.Items.Count == 0 ? size.Width : Spacing + size.Width;
            row.Items.Add(child);
            row.Height = Math.Max(row.Height, size.Height);
        }
        return [.. rows.Where(row => row.Items.Count > 0)];
    }
}

public static partial class LinkText
{
    public static void Show(TextBlock block, string markdown, Action<string> open)
    {
        block.Inlines.Clear();
        var position = 0;
        foreach (Match link in Link().Matches(markdown))
        {
            if (link.Index > position) block.Inlines.Add(new Run(markdown[position..link.Index]));
            var address = link.Groups[2].Value;
            var hyperlink = new Hyperlink(new Run(link.Groups[1].Value));
            hyperlink.SetResourceReference(TextElement.ForegroundProperty, "Palette.Accent");
            hyperlink.Click += (_, _) => open(address);
            block.Inlines.Add(hyperlink);
            position = link.Index + link.Length;
        }
        if (position < markdown.Length) block.Inlines.Add(new Run(markdown[position..]));
    }

    public static string Plain(string markdown) => Link().Replace(markdown, "$1");

    [GeneratedRegex(@"\[([^\]]+)\]\(([^)]+)\)")]
    private static partial Regex Link();
}

public static class WalkthroughColors
{
    private static readonly (string Name, uint Light, uint Dark)[] Colors =
    [
        ("Walkthrough.Record", 0xC02E26, 0xFF7A70),
        ("Walkthrough.Orange", 0xB25E14, 0xF0A35E),
        ("Walkthrough.OrangeTint", 0xFDF1E6, 0x45331F),
        ("Walkthrough.Blue", 0x1F5E86, 0x7DB8E0),
        ("Walkthrough.BlueTint", 0xE6F2F9, 0x1F3542),
    ];

    public static void Apply(ResourceDictionary resources)
    {
        foreach (var (name, light, dark) in Colors)
        {
            var hex = Palette.IsDark ? dark : light;
            var brush = new SolidColorBrush(Color.FromRgb((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex));
            brush.Freeze();
            resources[name] = brush;
        }
    }
}
