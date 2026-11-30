using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;

namespace DigisensusRecorder.App;

public static class Highlighting
{
    public static readonly DependencyProperty SnippetProperty = DependencyProperty.RegisterAttached(
        "Snippet", typeof(string), typeof(Highlighting), new PropertyMetadata(null, SnippetChanged));

    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text", typeof(string), typeof(Highlighting), new PropertyMetadata(null, RangesChanged));

    public static readonly DependencyProperty RangesProperty = DependencyProperty.RegisterAttached(
        "Ranges", typeof(IReadOnlyList<TextHighlight>), typeof(Highlighting), new PropertyMetadata(null, RangesChanged));

    public static string? GetSnippet(DependencyObject target) => (string?)target.GetValue(SnippetProperty);

    public static void SetSnippet(DependencyObject target, string? value) => target.SetValue(SnippetProperty, value);

    public static string? GetText(DependencyObject target) => (string?)target.GetValue(TextProperty);

    public static void SetText(DependencyObject target, string? value) => target.SetValue(TextProperty, value);

    public static IReadOnlyList<TextHighlight>? GetRanges(DependencyObject target) =>
        (IReadOnlyList<TextHighlight>?)target.GetValue(RangesProperty);

    public static void SetRanges(DependencyObject target, IReadOnlyList<TextHighlight>? value) => target.SetValue(RangesProperty, value);

    private static void SnippetChanged(DependencyObject target, DependencyPropertyChangedEventArgs change)
    {
        if (target is not TextBlock block) return;
        block.Inlines.Clear();
        var bold = false;
        foreach (var part in ((string?)change.NewValue ?? "").Split('«'))
        {
            var pieces = part.Split('»');
            for (var index = 0; index < pieces.Length; index++)
            {
                if (pieces[index].Length == 0) continue;
                var run = new Run(pieces[index]);
                if (bold && index == 0) run.FontWeight = FontWeights.Bold;
                block.Inlines.Add(run);
            }
            bold = true;
        }
    }

    private static void RangesChanged(DependencyObject target, DependencyPropertyChangedEventArgs change)
    {
        if (target is not TextBlock block) return;
        var text = GetText(block) ?? "";
        var ranges = (GetRanges(block) ?? []).Where(range => range.Start >= 0 && range.Start + range.Length <= text.Length)
            .OrderBy(range => range.Start).ToList();
        block.Inlines.Clear();
        var position = 0;
        foreach (var range in ranges)
        {
            if (range.Start < position) continue;
            if (range.Start > position) block.Inlines.Add(new Run(text[position..range.Start]));
            block.Inlines.Add(new Run(text.Substring(range.Start, range.Length))
            {
                Background = Palette.Brush(range.IsCurrent ? "CurrentMatch" : "Match"),
            });
            position = range.Start + range.Length;
        }
        if (position < text.Length) block.Inlines.Add(new Run(text[position..]));
    }
}

public sealed class PaletteBrush : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string name && Application.Current.Resources[$"Palette.{name}"] is Brush brush ? brush : Brushes.Transparent;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => DependencyProperty.UnsetValue;
}
