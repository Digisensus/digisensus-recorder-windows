using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public partial class CallDetailView : UserControl
{
    private static readonly int[] Durations = [15, 30, 45, 60, 90, 120, 180];

    private CallDetailViewModel? shown;
    private Popup? open;

    public CallDetailView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Show(DataContext as CallDetailViewModel);
    }

    public ContentControl Player => PlayerHost;

    private CallDetailViewModel Detail => (CallDetailViewModel)DataContext;

    private void Show(CallDetailViewModel? detail)
    {
        if (shown is not null)
        {
            shown.PropertyChanged -= DetailChanged;
            shown.Tags.CollectionChanged -= TagsChanged;
            shown.ScrollToSegment -= ScrollTo;
        }
        shown = detail;
        if (detail is null) return;
        detail.PropertyChanged += DetailChanged;
        detail.Tags.CollectionChanged += TagsChanged;
        detail.ScrollToSegment += ScrollTo;
        RebuildMeta();
    }

    private void DetailChanged(object? sender, PropertyChangedEventArgs change)
    {
        if (change.PropertyName is nameof(CallDetailViewModel.When) or nameof(CallDetailViewModel.Duration)) RebuildMeta();
    }

    private void TagsChanged(object? sender, NotifyCollectionChangedEventArgs change) => RebuildMeta();

    private void RebuildMeta()
    {
        Meta.Children.Clear();
        if (shown is not { } detail) return;
        Meta.Children.Add(MetaText(detail.When));
        Meta.Children.Add(MetaText("·"));
        Meta.Children.Add(MetaText(detail.Duration));
        foreach (var tag in detail.Tags)
        {
            var chip = new ContentControl
            {
                Content = tag,
                ContentTemplate = (DataTemplate)FindResource("TagChip"),
                Focusable = false,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 2, 0),
            };
            var menu = new ContextMenu();
            menu.Items.Add(RecordingMenu.Item(L.T("Remove “{0}”", tag), () => detail.RemoveTag(tag)));
            menu.Items.Add(RecordingMenu.Item(L.T("Show Calls Tagged “{0}”", tag), () => detail.Parent.ShowCallsTagged(tag)));
            chip.ContextMenu = menu;
            Meta.Children.Add(chip);
        }
        Meta.Children.Add(AddTagButton());
    }

    private TextBlock MetaText(string text) => new()
    {
        Text = text,
        FontSize = 13,
        Foreground = Palette.Brush("Secondary"),
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(0, 0, 8, 4),
    };

    private Button AddTagButton()
    {
        var outline = new Rectangle
        {
            RadiusX = 11,
            RadiusY = 11,
            Stroke = Palette.Brush("Tertiary"),
            StrokeThickness = 1,
            StrokeDashArray = [3, 2],
            Opacity = 0.5,
        };
        var label = new TextBlock
        {
            Text = L.T("+ Tag"),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = Palette.Brush("Secondary"),
            Margin = new Thickness(8, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var content = new Grid { Height = 22 };
        content.Children.Add(outline);
        content.Children.Add(label);
        var button = new Button
        {
            Style = (Style)FindResource("LinkButton"),
            Content = content,
            Margin = new Thickness(0, 0, 0, 4),
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = L.T("Add tag"),
        };
        button.Click += (_, _) => OfferTags(button);
        return button;
    }

    private void OfferTags(UIElement target)
    {
        var detail = Detail;
        detail.AddingTag = true;
        var field = Field(L.T("New or existing tag"));
        var suggestions = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        void Fill()
        {
            suggestions.Children.Clear();
            foreach (var tag in detail.TagSuggestions)
            {
                var chip = new Button
                {
                    Style = (Style)FindResource("LinkButton"),
                    Content = tag,
                    ContentTemplate = (DataTemplate)FindResource("TagChip"),
                };
                chip.Click += (_, _) => Add(tag);
                suggestions.Children.Add(chip);
            }
            suggestions.Visibility = suggestions.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        void Add(string tag)
        {
            detail.AddTag(tag);
            ClosePopup();
        }
        field.TextChanged += (_, _) =>
        {
            detail.NewTag = field.Text;
            Fill();
        };
        field.KeyDown += (_, key) =>
        {
            if (key.Key == Key.Enter) Add(field.Text);
        };
        Fill();
        var panel = new StackPanel { Width = 236 };
        panel.Children.Add(field);
        panel.Children.Add(suggestions);
        OpenPopup(target, panel, field);
    }

    private void NameSpeaker(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not SegmentRowModel { SpeakerNumber: { } number } row) return;
        var detail = Detail;
        var field = Field(L.T("Speaker {0}", number + 1));
        AutomationProperties.SetName(field, L.T("Speaker’s name"));
        field.Text = row.SpeakerName;
        void Save()
        {
            detail.SetSpeakerName(number, field.Text);
            ClosePopup();
        }
        field.KeyDown += (_, key) =>
        {
            if (key.Key == Key.Enter) Save();
        };
        var panel = new StackPanel { Width = 252 };
        panel.Children.Add(new TextBlock { Text = L.T("Who is speaking?"), FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) });
        panel.Children.Add(field);
        panel.Children.Add(new TextBlock
        {
            Text = L.T("The name replaces the label wherever this person speaks in this call."),
            FontSize = 12,
            Foreground = Palette.Brush("Secondary"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 10, 0, 10),
        });
        panel.Children.Add(Buttons(L.T("Save"), Save));
        OpenPopup((UIElement)sender, panel, field);
    }

    private void EditAgreement(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not AgreementRowModel row) return;
        var detail = Detail;
        var agreement = row.Agreement;
        var settings = ((RecorderApplication)Application.Current).Settings;
        var destinations = CalendarDestinationExtensions.AllCases.Where(destination => destination != CalendarDestination.ThisMac).ToList();
        var saved = CalendarDestinationExtensions.FromRawValue(settings.GetString(CalendarDestinationExtensions.StorageKey));
        var start = agreement.Start is { } instant ? LocalCalendar.Current.WallClock(instant) : DateTime.Now;

        var destination = new ComboBox { ItemsSource = destinations.Select(WindowsTitle).ToList(), HorizontalAlignment = HorizontalAlignment.Stretch };
        destination.SelectedIndex = Math.Max(0, destinations.IndexOf(saved ?? CalendarDestination.Google));
        var title = Field(L.T("Title"));
        title.Text = agreement.Title;
        var date = new DatePicker { SelectedDate = start.Date, HorizontalAlignment = HorizontalAlignment.Stretch };
        var time = Field("09:00");
        time.Text = agreement.IsAllDay ? "09:00" : start.ToString("HH:mm", CultureInfo.InvariantCulture);
        var allDay = new CheckBox { Content = L.T("All day"), IsChecked = agreement.IsAllDay };
        var wanted = agreement.DurationMinutes ?? Agreement.DefaultMinutes;
        var duration = new ComboBox
        {
            ItemsSource = Durations.Select(minutes => Recording.MinutesText(minutes * 60)).ToList(),
            SelectedIndex = Array.IndexOf(Durations, Durations.MinBy(minutes => Math.Abs(minutes - wanted))),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        var explanation = new TextBlock { FontSize = 11, Foreground = Palette.Brush("Tertiary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 10) };
        var timeRow = Labelled(L.T("Time"), time);
        var durationRow = Labelled(L.T("Duration"), duration);
        void Reflect()
        {
            var timed = allDay.IsChecked != true;
            timeRow.Visibility = timed ? Visibility.Visible : Visibility.Collapsed;
            durationRow.Visibility = timed ? Visibility.Visible : Visibility.Collapsed;
            explanation.Text = WindowsExplanation(destinations[Math.Max(0, destination.SelectedIndex)]);
        }
        allDay.Click += (_, _) => Reflect();
        destination.SelectionChanged += (_, _) => Reflect();
        Reflect();

        void Add()
        {
            var cleaned = title.Text.Trim();
            if (cleaned.Length == 0) return;
            var day = date.SelectedDate ?? start.Date;
            var timed = allDay.IsChecked != true;
            var minutes = timed ? Agreement.MinutesIntoDay(time.Text) ?? 9 * 60 : 0;
            var chosen = destinations[Math.Max(0, destination.SelectedIndex)];
            settings.Set(CalendarDestinationExtensions.StorageKey, chosen.RawValue());
            detail.AddToCalendar(agreement with
            {
                Title = cleaned,
                Day = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                Time = timed ? Agreement.TimeOf(minutes) : null,
                DurationMinutes = timed ? Durations[Math.Max(0, duration.SelectedIndex)] : null,
            }, chosen);
            ClosePopup();
        }

        var panel = new StackPanel { Width = 328 };
        panel.Children.Add(new TextBlock { Text = L.T("Add to Calendar"), FontSize = 14, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 12) });
        panel.Children.Add(Labelled(L.T("Add to"), destination));
        panel.Children.Add(Labelled(L.T("Title"), title));
        panel.Children.Add(Labelled(L.T("Date"), date));
        panel.Children.Add(timeRow);
        panel.Children.Add(Labelled("", allDay));
        panel.Children.Add(durationRow);
        panel.Children.Add(explanation);
        panel.Children.Add(Buttons(L.T("Add"), Add));
        OpenPopup((UIElement)sender, panel, title);
    }

    private static string WindowsTitle(CalendarDestination destination) => destination.Title();

    private static string WindowsExplanation(CalendarDestination destination) => destination == CalendarDestination.OtherApp
        ? L.T("Opens the event in the app your computer uses for calendar files.")
        : destination.Explanation();

    private static FrameworkElement Labelled(string label, FrameworkElement control)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var text = new TextBlock { Text = label, Width = 76, VerticalAlignment = VerticalAlignment.Center, Foreground = Palette.Brush("Secondary") };
        DockPanel.SetDock(text, Dock.Left);
        row.Children.Add(text);
        row.Children.Add(control);
        return row;
    }

    private TextBox Field(string prompt) => new()
    {
        Style = (Style)FindResource("Field"),
        ToolTip = prompt,
        HorizontalAlignment = HorizontalAlignment.Stretch,
    };

    private FrameworkElement Buttons(string confirm, Action run)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Style = (Style)FindResource("SoftButton"), Content = L.T("Cancel"), Margin = new Thickness(0, 0, 8, 0) };
        cancel.Click += (_, _) => ClosePopup();
        var accept = new Button { Style = (Style)FindResource("AccentButton"), Content = confirm, Height = 30, Padding = new Thickness(16, 0, 16, 0), FontSize = 13 };
        accept.Click += (_, _) => run();
        row.Children.Add(cancel);
        row.Children.Add(accept);
        return row;
    }

    private void OpenPopup(UIElement target, FrameworkElement content, UIElement? focus)
    {
        ClosePopup();
        var card = new Border
        {
            Style = (Style)FindResource("Card"),
            Padding = new Thickness(14),
            Margin = new Thickness(8),
            Child = content,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 2, Opacity = 0.18, Color = Colors.Black },
        };
        TextElement.SetForeground(card, Palette.Brush("Ink"));
        var popup = new Popup
        {
            PlacementTarget = target,
            Placement = PlacementMode.Bottom,
            StaysOpen = false,
            AllowsTransparency = true,
            Child = card,
        };
        popup.Closed += (_, _) =>
        {
            if (ReferenceEquals(open, popup)) open = null;
            if (shown is not null) shown.AddingTag = false;
        };
        open = popup;
        popup.IsOpen = true;
        if (focus is not null) Dispatcher.BeginInvoke(() => focus.Focus());
    }

    private void ClosePopup()
    {
        if (open is { } popup) popup.IsOpen = false;
        open = null;
    }

    private void ScrollTo(int index, bool center)
    {
        if (shown is null || index < 0 || index >= shown.Segments.Count) return;
        Transcript.ScrollIntoView(shown.Segments[index]);
    }

    private void RunOffer(object sender, RoutedEventArgs e) => Detail.RunOffer();

    private void Submit(object sender, RoutedEventArgs e) => Detail.Parent.Submit(Detail.Recording);

    private void ShowMore(object sender, RoutedEventArgs e)
    {
        OpenBelow(More, RecordingMenu.Build(Detail.Parent, Detail.Recording));
    }

    private void OpenBelow(Button button, ContextMenu menu)
    {
        menu.FontFamily = FontFamily;
        menu.PlacementTarget = button;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void Reveal(object sender, RoutedEventArgs e) => Detail.Parent.Reveal(Detail.Recording);

    private void TitleKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        Detail.Save();
        Keyboard.ClearFocus();
    }

    private void SaveNow(object sender, RoutedEventArgs e) => (DataContext as CallDetailViewModel)?.Save();

    private void Redo(object sender, RoutedEventArgs e) => Detail.Redo();

    private void CopyDecisions(object sender, RoutedEventArgs e) => Detail.CopyDecisions();

    private void CopyActions(object sender, RoutedEventArgs e) => Detail.CopyActions();

    private void ShowSendMenu(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        OpenBelow(button, button.ContextMenu);
    }

    private void ShareActions(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is { } window) ShareSheet.Show(window, Detail.ShareTitle, Detail.ActionsList);
    }

    private void PlayFromRow(object sender, RoutedEventArgs e)
    {
        var seconds = ((FrameworkElement)sender).DataContext switch
        {
            DecisionRowModel decision => decision.AtSeconds,
            ActionRowModel action => action.AtSeconds,
            _ => null,
        };
        if (seconds is { } at) Detail.Play(at);
    }

    private void ToggleAction(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is ActionRowModel action) Detail.SetActionDone(action);
    }

    private void DismissAgreement(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is AgreementRowModel row) Detail.Dismiss(row);
    }

    private void PlayAgreement(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is AgreementRowModel { Agreement.AtSeconds: { } at }) Detail.Play(at);
    }

    private void PreviousMatch(object sender, RoutedEventArgs e) => Detail.Step(-1);

    private void NextMatch(object sender, RoutedEventArgs e) => Detail.Step(1);

    private void ClearQuery(object sender, RoutedEventArgs e) => Detail.Query = "";

    public void FocusTranscriptSearch()
    {
        TranscriptSearchBox.Focus();
        TranscriptSearchBox.SelectAll();
    }

    private void QueryKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Detail.Step(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1);
        else if (e.Key == Key.Escape) Detail.Query = "";
    }

    private void TranscriptScrolled(object sender, MouseWheelEventArgs e) => Detail.UserScrolled();

    private void SegmentClicked(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 && ((FrameworkElement)sender).DataContext is SegmentRowModel row) Detail.Play(row.StartTime);
    }

    private void PlayFromSegment(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is SegmentRowModel row) Detail.Play(row.StartTime);
    }

    private void Follow(object sender, RoutedEventArgs e) => Detail.Follow();
}
