using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public sealed record Banner(string Glyph, string Tint, string Title, string Detail, string? Button = null, Action? Action = null)
{
    public int DetailLines { get; init; } = 1;

    public string? SecondButton { get; init; }

    public Action? SecondAction { get; init; }
}

public sealed class BannerPresenter
{
    private const double Margin = 12;
    private const double DetailLineHeight = 15;

    private readonly DispatcherTimer dismissTimer = new();
    private Window? panel;

    public BannerPresenter() => dismissTimer.Tick += (_, _) => Dismiss();

    public void Show(Banner banner, double seconds)
    {
        dismissTimer.Stop();
        panel ??= NewPanel();
        panel.Content = View(banner);
        panel.Opacity = panel.IsVisible ? panel.Opacity : 0;
        panel.Show();
        panel.UpdateLayout();
        var area = SystemParameters.WorkArea;
        panel.Left = area.Right - panel.ActualWidth - Margin;
        panel.Top = area.Bottom - panel.ActualHeight - Margin;
        panel.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromSeconds(0.2)));
        dismissTimer.Interval = TimeSpan.FromSeconds(seconds);
        dismissTimer.Start();
    }

    public void Dismiss()
    {
        dismissTimer.Stop();
        if (panel is not { IsVisible: true } shown) return;
        var fade = new DoubleAnimation(0, TimeSpan.FromSeconds(0.25));
        fade.Completed += (_, _) =>
        {
            if (dismissTimer.IsEnabled) return;
            shown.Content = null;
            shown.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
            {
                if (!dismissTimer.IsEnabled) shown.Hide();
            });
        };
        shown.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    private static Window NewPanel() => new()
    {
        WindowStyle = WindowStyle.None,
        AllowsTransparency = true,
        Background = Brushes.Transparent,
        ShowInTaskbar = false,
        ShowActivated = false,
        Topmost = true,
        ResizeMode = ResizeMode.NoResize,
        SizeToContent = SizeToContent.WidthAndHeight,
        Focusable = false,
        FlowDirection = TextDirection.Interface,
    };

    private FrameworkElement View(Banner banner)
    {
        var tint = Palette.Brush(banner.Tint);
        var row = new DockPanel { Width = 332 };

        var icon = new TextBlock
        {
            Text = banner.Glyph,
            FontFamily = (FontFamily)Application.Current.Resources["IconFont"],
            FontSize = 22,
            Foreground = tint,
            Width = 28,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0),
        };
        DockPanel.SetDock(icon, Dock.Left);
        row.Children.Add(icon);

        var close = new Button
        {
            Style = (Style)Application.Current.Resources["IconButton"],
            Content = Glyph.Close,
            FontSize = 10,
            Width = 22,
            Height = 22,
            ToolTip = L.T("Dismiss"),
            Margin = new Thickness(8, 0, 0, 0),
        };
        close.Click += (_, _) => Dismiss();
        DockPanel.SetDock(close, Dock.Right);
        row.Children.Add(close);

        if (banner.Button is { } title)
        {
            var action = new Button
            {
                Style = (Style)Application.Current.Resources["StrongButton"],
                Background = tint,
                Foreground = Brushes.White,
                Content = title,
                Height = 28,
                Padding = new Thickness(12, 0, 12, 0),
                FontSize = 13,
                Margin = new Thickness(8, 0, 0, 0),
            };
            action.Click += (_, _) =>
            {
                banner.Action?.Invoke();
                Dismiss();
            };
            DockPanel.SetDock(action, Dock.Right);
            row.Children.Add(action);
        }

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = banner.Title, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Palette.Brush("Ink"), TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = banner.DetailLines > 1 ? TextWrapping.Wrap : TextWrapping.NoWrap });
        text.Children.Add(new TextBlock
        {
            Text = banner.Detail,
            FontSize = 11,
            Foreground = Palette.Brush("Secondary"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = banner.DetailLines > 1 ? TextWrapping.Wrap : TextWrapping.NoWrap,
            LineHeight = DetailLineHeight,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            MaxHeight = DetailLineHeight * banner.DetailLines,
            Margin = new Thickness(0, 2, 0, 0),
        });
        if (banner.SecondButton is { } secondTitle)
        {
            var second = new Button
            {
                Style = (Style)Application.Current.Resources["LinkButton"],
                Content = secondTitle,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 5, 0, 0),
            };
            second.Click += (_, _) =>
            {
                banner.SecondAction?.Invoke();
                Dismiss();
            };
            text.Children.Add(second);
        }
        row.Children.Add(text);

        return new Border
        {
            Background = Palette.Brush("Card"),
            BorderBrush = Palette.Brush("Border"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(14, 12, 14, 12),
            Margin = new Thickness(10),
            Child = row,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.2, Color = Colors.Black },
        };
    }
}
