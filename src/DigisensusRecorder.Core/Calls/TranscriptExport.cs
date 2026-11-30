using System.Globalization;

namespace DigisensusRecorder.Core;

public enum TranscriptFormat
{
    Text,
    Markdown,
    Srt,
    Csv,
    Json,
}

public static class TranscriptFormatExtensions
{
    public static IReadOnlyList<TranscriptFormat> AllCases { get; } =
        [TranscriptFormat.Text, TranscriptFormat.Markdown, TranscriptFormat.Srt, TranscriptFormat.Csv, TranscriptFormat.Json];

    public static TranscriptFormat? Named(string name) => name.Lowercased() switch
    {
        "text" or "txt" or "plain" => TranscriptFormat.Text,
        "markdown" or "md" => TranscriptFormat.Markdown,
        "srt" or "subtitles" => TranscriptFormat.Srt,
        "csv" => TranscriptFormat.Csv,
        "json" => TranscriptFormat.Json,
        _ => null,
    };

    public static string RawValue(this TranscriptFormat format) => format switch
    {
        TranscriptFormat.Text => "text",
        TranscriptFormat.Markdown => "markdown",
        TranscriptFormat.Srt => "srt",
        TranscriptFormat.Csv => "csv",
        _ => "json",
    };

    public static string Title(this TranscriptFormat format) => format switch
    {
        TranscriptFormat.Text => L.T("Plain Text"),
        TranscriptFormat.Markdown => "Markdown",
        TranscriptFormat.Srt => L.T("Subtitles (SRT)"),
        TranscriptFormat.Csv => L.T("Spreadsheet (CSV)"),
        _ => "JSON",
    };

    public static string FileExtension(this TranscriptFormat format) => format switch
    {
        TranscriptFormat.Text => "txt",
        TranscriptFormat.Markdown => "md",
        TranscriptFormat.Srt => "srt",
        TranscriptFormat.Csv => "csv",
        _ => "json",
    };

    public static string ContentType(this TranscriptFormat format) => format switch
    {
        TranscriptFormat.Text => "text/plain",
        TranscriptFormat.Markdown => "text/markdown",
        TranscriptFormat.Srt => "application/x-subrip",
        TranscriptFormat.Csv => "text/csv",
        _ => "application/json",
    };
}

public sealed record TranscriptExport(Recording Recording, IReadOnlyList<TranscriptSegment> Segments)
{
    public IReadOnlyList<Agreement> Agreements { get; init; } = [];

    public string Render(TranscriptFormat format) => format switch
    {
        TranscriptFormat.Text => PlainText,
        TranscriptFormat.Markdown => Markdown,
        TranscriptFormat.Srt => Srt,
        TranscriptFormat.Csv => Csv,
        _ => Json,
    };

    public string SuggestedFileName(TranscriptFormat format) => Recording.Heading.SafeFileName() + "." + format.FileExtension();

    private string When => $"{DateText.LongDateShortTime(Recording.StartedAt)} · {Recording.DurationText}";

    private string Speaker(TranscriptSegment segment) => Recording.ExportLabel(segment, localized: true);

    private string PlainText
    {
        get
        {
            var lines = new List<string> { Recording.Heading, When, "" };
            lines.AddRange(Segments.Select(segment => $"[{Clock.Text(segment.StartTime)}] {Speaker(segment)}: {segment.Text}"));
            return string.Join("\n", lines) + "\n";
        }
    }

    private string Markdown
    {
        get
        {
            var lines = new List<string> { $"# {Recording.Heading}", "", When, "" };
            if (Recording.Tags.Count > 0) lines.AddRange([L.T("Tags: {0}", string.Join(", ", Recording.Tags)), ""]);
            if (Recording.SummaryLong is { } summary) lines.AddRange(["## " + L.T("Summary"), "", summary, ""]);
            if (Recording.SummaryPoints is { Count: > 0 } points) lines.AddRange([.. points.Select(point => $"- {point}"), ""]);
            if (Recording.SummaryDecisions is { } decisions)
            {
                lines.AddRange(["## " + L.T("Decisions"), "", .. decisions.Select(decision => decision.Markdown), ""]);
            }
            if (Recording.SummaryActions is { } actions)
            {
                lines.AddRange(["## " + L.T("Action items"), "", .. actions.Select(action => action.Markdown), ""]);
            }
            if (Agreements.Count > 0)
            {
                lines.AddRange(["## " + L.T("Agreed in this call"), ""]);
                lines.AddRange(Agreements.Select(agreement =>
                    $"- {agreement.Day}{(agreement.Time is { } time ? $" {time}" : "")}: {agreement.Title}"));
                lines.Add("");
            }
            lines.AddRange(["## " + L.T("Transcript"), ""]);
            lines.AddRange(Segments.Select(segment => $"**{Speaker(segment)}** [{Clock.Text(segment.StartTime)}]: {segment.Text}  "));
            return string.Join("\n", lines) + "\n";
        }
    }

    private string Srt => string.Join("\n", Segments.Select((segment, index) =>
        string.Create(CultureInfo.InvariantCulture,
            $"{index + 1}\n{SrtClock(segment.StartTime)} --> {SrtClock(Math.Max(segment.EndTime, segment.StartTime + 0.5))}\n")
        + $"{Speaker(segment)}: {segment.Text}\n"));

    private static string SrtClock(double time)
    {
        var milliseconds = (long)Math.Round(time * 1000, MidpointRounding.AwayFromZero);
        return string.Create(CultureInfo.InvariantCulture,
            $"{milliseconds / 3_600_000:00}:{milliseconds / 60_000 % 60:00}:{milliseconds / 1000 % 60:00},{milliseconds % 1000:000}");
    }

    private string Csv
    {
        get
        {
            string[] header = [L.T("Time"), L.T("Speaker"), L.T("Text"), L.T("Start seconds"), L.T("End seconds")];
            var rows = Segments.Select(segment => new[]
            {
                Clock.Text(segment.StartTime), Speaker(segment), segment.Text,
                Strings.FixedTwoDecimals(segment.StartTime), Strings.FixedTwoDecimals(segment.EndTime),
            });
            var lines = new[] { header }.Concat(rows).Select(row => string.Join(",", row.Select(CsvField)));
            return "\uFEFF" + string.Join("\r\n", lines) + "\r\n";
        }
    }

    private static string CsvField(string value)
    {
        var needsQuotes = value.Any(character => character is ',' or '"' or '\n' or '\r' or '\u000B' or '\u000C' or '\u0085' or '\u2028' or '\u2029');
        return needsQuotes ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }

    private string Json
    {
        get
        {
            var document = new Dictionary<string, object?>
            {
                ["title"] = Recording.Heading,
                ["started_at"] = DateText.InternetUTC(Recording.StartedAt),
                ["transcript"] = Segments.Select(segment => new Dictionary<string, object?>
                {
                    ["speaker"] = Recording.ExportLabel(segment, localized: false),
                    ["start"] = segment.StartTime,
                    ["end"] = segment.EndTime,
                    ["text"] = segment.Text,
                }).ToList(),
            };
            if (Recording.Duration is { } duration) document["duration_seconds"] = duration;
            if (Recording.TranscriptLanguage is { } language) document["language"] = language;
            if (Recording.SummaryLong is { } summary) document["summary"] = summary;
            if (Recording.SummaryPoints is { } points) document["points"] = points;
            if (Recording.SummaryDecisions is { } decisions) document["decisions"] = decisions.Select(decision => decision.JsonObject).ToList();
            if (Recording.SummaryActions is { } actions) document["actions"] = actions.Select(action => action.JsonObject).ToList();
            if (Recording.Tags.Count > 0) document["tags"] = Recording.Tags;
            if (Agreements.Count > 0) document["agreements"] = Agreements.Select(agreement => agreement.JsonObject).ToList();
            return JsonText.Pretty(document) + "\n";
        }
    }
}
