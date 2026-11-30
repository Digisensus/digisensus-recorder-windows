using System.Windows;
using System.Windows.Controls;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public static class TextDirection
{
    public static readonly DependencyProperty FollowsProperty = DependencyProperty.RegisterAttached(
        "Follows", typeof(string), typeof(TextDirection), new PropertyMetadata(null, FollowsChanged));

    public static FlowDirection Interface { get; private set; } = FlowDirection.LeftToRight;

    public static bool IsRightToLeft => Interface == FlowDirection.RightToLeft;

    public static void Use(string language) =>
        Interface = AppLanguage.IsRightToLeft(language) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

    public static void Apply(Window window) => window.FlowDirection = Interface;

    public static string? GetFollows(DependencyObject target) => (string?)target.GetValue(FollowsProperty);

    public static void SetFollows(DependencyObject target, string? value) => target.SetValue(FollowsProperty, value);

    private static void FollowsChanged(DependencyObject target, DependencyPropertyChangedEventArgs change)
    {
        if (target is not FrameworkElement element) return;
        var direction = AppLanguage.StartsRightToLeft((string?)change.NewValue ?? "") switch
        {
            true => FlowDirection.RightToLeft,
            false => FlowDirection.LeftToRight,
            null => Interface,
        };
        var alignment = direction == Interface ? TextAlignment.Left : TextAlignment.Right;
        element.FlowDirection = direction;
        if (element is TextBlock block) block.TextAlignment = alignment;
        if (element is TextBox box) box.TextAlignment = alignment;
    }
}
