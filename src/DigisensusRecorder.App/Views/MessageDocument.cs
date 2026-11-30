using System.Net;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media.Imaging;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public static partial class MessageDocument
{
    private static readonly HashSet<string> Dropped = new(StringComparer.OrdinalIgnoreCase) { "script", "style", "head", "title" };

    public static FlowDocument Of(BroadcastMessage message, Action<string> open)
    {
        var document = new FlowDocument
        {
            PagePadding = new Thickness(36, 28, 36, 48),
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI Variable Text, Segoe UI"),
            FontSize = 14,
            Background = Palette.Brush("Canvas"),
            Foreground = Palette.Brush("Ink"),
            TextAlignment = TextAlignment.Left,
        };
        document.Blocks.Add(new Paragraph(new Run(message.Title)) { FontSize = 22, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 4) });
        document.Blocks.Add(new Paragraph(new Run(LocalCalendar.Current.WallClock(message.PublishedAt).ToString("D", System.Globalization.CultureInfo.CurrentCulture)))
        {
            FontSize = 12,
            Foreground = Palette.Brush("Tertiary"),
            Margin = new Thickness(0, 0, 0, 22),
        });
        new Builder(document, open).Add(message.Html);
        return document;
    }

    [GeneratedRegex(@"<(/?)([a-zA-Z][a-zA-Z0-9]*)([^>]*)>|<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex Tag();

    [GeneratedRegex(@"(href|src|alt)\s*=\s*(""([^""]*)""|'([^']*)')", RegexOptions.IgnoreCase)]
    private static partial Regex Attribute();

    private sealed class Builder(FlowDocument document, Action<string> open)
    {
        private readonly Stack<List> lists = new();
        private readonly Stack<Span> spans = new();
        private Paragraph? paragraph;
        private ListItem? item;
        private string? dropping;

        public void Add(string html)
        {
            var position = 0;
            foreach (Match tag in Tag().Matches(html))
            {
                Text(html[position..tag.Index]);
                position = tag.Index + tag.Length;
                if (!tag.Groups[2].Success) continue;
                var name = tag.Groups[2].Value.ToLowerInvariant();
                if (tag.Groups[1].Value == "/") Close(name);
                else Open(name, tag.Groups[3].Value);
            }
            Text(html[position..]);
        }

        private void Open(string name, string attributes)
        {
            if (dropping is not null) return;
            if (Dropped.Contains(name))
            {
                dropping = name;
                return;
            }
            switch (name)
            {
                case "h1" or "h2" or "h3" or "h4":
                    Start(new Paragraph
                    {
                        FontSize = name == "h1" ? 20 : name == "h2" ? 17 : 15,
                        FontWeight = FontWeights.Bold,
                        Margin = new Thickness(0, name == "h2" ? 24 : 20, 0, 8),
                    });
                    break;
                case "p" or "div":
                    Start(NewParagraph());
                    break;
                case "ul" or "ol":
                    paragraph = null;
                    var list = new List { MarkerStyle = name == "ol" ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc, Margin = new Thickness(0, 0, 0, 12) };
                    if (item is not null) item.Blocks.Add(list);
                    else document.Blocks.Add(list);
                    lists.Push(list);
                    break;
                case "li" when lists.Count > 0:
                    item = new ListItem();
                    lists.Peek().ListItems.Add(item);
                    paragraph = new Paragraph { Margin = new Thickness(0, 3, 0, 3) };
                    item.Blocks.Add(paragraph);
                    break;
                case "strong" or "b":
                    Push(new Bold());
                    break;
                case "em" or "i":
                    Push(new Italic());
                    break;
                case "a":
                    var link = new Hyperlink { Foreground = Palette.Brush("Accent") };
                    if (Value(attributes, "href") is { } address && IsAllowed(address))
                    {
                        link.Click += (_, _) => open(address);
                    }
                    Push(link);
                    break;
                case "br":
                    Inlines().Add(new LineBreak());
                    break;
                case "img":
                    Image(Value(attributes, "src"));
                    break;
            }
        }

        private void Close(string name)
        {
            if (dropping is not null)
            {
                if (dropping == name) dropping = null;
                return;
            }
            switch (name)
            {
                case "h1" or "h2" or "h3" or "h4" or "p" or "div":
                    paragraph = null;
                    spans.Clear();
                    break;
                case "ul" or "ol" when lists.Count > 0:
                    lists.Pop();
                    item = null;
                    paragraph = null;
                    break;
                case "li":
                    item = null;
                    paragraph = null;
                    spans.Clear();
                    break;
                case "strong" or "b" or "em" or "i" or "a" when spans.Count > 0:
                    spans.Pop();
                    break;
            }
        }

        private void Text(string raw)
        {
            if (dropping is not null || raw.Length == 0) return;
            var text = Regex.Replace(WebUtility.HtmlDecode(raw), @"\s+", " ");
            if (text.Trim().Length == 0 && (paragraph is null || paragraph.Inlines.Count == 0)) return;
            Inlines().Add(new Run(text));
        }

        private InlineCollection Inlines()
        {
            if (spans.Count > 0) return spans.Peek().Inlines;
            if (paragraph is null) Start(NewParagraph());
            return paragraph!.Inlines;
        }

        private void Push(Span span)
        {
            Inlines().Add(span);
            spans.Push(span);
        }

        private void Start(Paragraph started)
        {
            spans.Clear();
            paragraph = started;
            if (item is not null) item.Blocks.Add(started);
            else document.Blocks.Add(started);
        }

        private static Paragraph NewParagraph() => new() { Margin = new Thickness(0, 0, 0, 12), LineHeight = 22 };

        private void Image(string? source)
        {
            if (source is null || !Uri.TryCreate(source, UriKind.Absolute, out var address) || address.Scheme != Uri.UriSchemeHttps) return;
            try
            {
                var picture = new Image { Source = new BitmapImage(address), MaxWidth = 620, Stretch = System.Windows.Media.Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left };
                document.Blocks.Add(new BlockUIContainer(picture) { Margin = new Thickness(0, 4, 0, 12) });
                paragraph = null;
            }
            catch (Exception error) when (error is NotSupportedException or IOException or UriFormatException)
            {
            }
        }

        private static string? Value(string attributes, string name)
        {
            foreach (Match attribute in Attribute().Matches(attributes))
            {
                if (!string.Equals(attribute.Groups[1].Value, name, StringComparison.OrdinalIgnoreCase)) continue;
                return WebUtility.HtmlDecode(attribute.Groups[3].Success ? attribute.Groups[3].Value : attribute.Groups[4].Value);
            }
            return null;
        }

        private static bool IsAllowed(string address) =>
            Uri.TryCreate(address, UriKind.Absolute, out var parsed) && parsed.Scheme is "http" or "https" or "mailto";
    }
}
