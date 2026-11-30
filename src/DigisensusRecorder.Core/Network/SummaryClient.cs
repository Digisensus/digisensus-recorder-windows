using System.Globalization;
using System.Text;
using System.Text.Json;

namespace DigisensusRecorder.Core;

public sealed class SummaryClient(SummarySettings settings, AppHttp http, AppVersion appVersion)
{
    private const int TranscriptCharacterLimit = 300_000;

    private static readonly HashSet<string> NamePlaceholders = ["me", "them", "you", "unknown", "null", "none", "n/a"];

    public SummarySettings Settings { get; } = settings;

    public static string Instructions => SummaryInstructions.Text;

    private AIPresetAPI Api => Settings.Api(AIPurpose.Summary);

    public async Task<CallSummary> SummarizeAsync(
        IReadOnlyList<TranscriptSegment> segments, IReadOnlyList<string>? knownTags = null, DateTimeOffset? recordedAt = null,
        string? languageRule = null, Func<TranscriptSegment, string>? label = null, CancellationToken cancellation = default)
    {
        label ??= segment => segment.Channel == TranscriptChannel.Me ? "Me" : "Them";
        var transcript = string.Join("\n", segments.Select(segment =>
        {
            var seconds = (long)segment.StartTime;
            return string.Create(CultureInfo.InvariantCulture, $"[{seconds / 60}:{seconds % 60:00}] {label(segment)}: {segment.Text}");
        }));
        if (transcript.Length > TranscriptCharacterLimit && transcript.CharacterCount() > TranscriptCharacterLimit)
        {
            transcript = transcript.Prefix(TranscriptCharacterLimit) + "\n[transcript cut off here]";
        }

        var instructions = Instructions + "\n" + (languageRule ?? SummaryLanguage.Rule(SummaryLanguage.MatchesCall));
        if (knownTags is { Count: > 0 })
        {
            instructions += $"\nTags already in use (reuse one when it fits): {string.Join(", ", knownTags.Take(40))}.";
        }
        if (recordedAt is { } recorded) instructions += "\n" + CallDateContext(recorded);
        var attempts = Api == AIPresetAPI.Anthropic
            ? MessagesAttempts(Settings.Model, instructions, transcript)
            : ChatCompletionAttempts(instructions, transcript);
        for (var index = 0; index < attempts.Count; index++)
        {
            var isLast = index == attempts.Count - 1;
            try
            {
                return Parse(await CompleteAsync(attempts[index], cancellation).ConfigureAwait(false), recordedAt);
            }
            catch (SummaryError error) when (error.Reason == SummaryError.Kind.Server && error.Status is 400 or 422 && !isLast)
            {
            }
            catch (SummaryError error) when (error.Reason == SummaryError.Kind.CutOff && !isLast)
            {
            }
        }
        throw SummaryError.EmptyAnswer();
    }

    public Task<string> CheckConnectionAsync(CancellationToken cancellation = default) =>
        ConnectionCheck.RunAsync(Settings, AIPurpose.Summary, http, appVersion, cancellation);

    private List<Dictionary<string, object?>> ChatCompletionAttempts(string instructions, string transcript)
    {
        Dictionary<string, object?> Plain() => new()
        {
            ["model"] = Settings.Model,
            ["messages"] = new[]
            {
                new Dictionary<string, object?> { ["role"] = "system", ["content"] = instructions },
                new Dictionary<string, object?> { ["role"] = "user", ["content"] = $"Transcript:\n{transcript}" },
            },
        };
        if (Settings.Provider == AIProvider.Digisensus) return [Plain()];
        Dictionary<string, object?> Tuned() => new(Plain()) { ["temperature"] = 0.2, ["max_tokens"] = 3000 };
        var attempts = new List<Dictionary<string, object?>> { Tuned(), Plain() };
        if (SendsChatTemplateHints)
        {
            attempts.Insert(0, new Dictionary<string, object?>(Tuned())
            {
                ["chat_template_kwargs"] = new Dictionary<string, object?> { ["enable_thinking"] = false },
            });
        }
        return attempts;
    }

    private static List<Dictionary<string, object?>> MessagesAttempts(string model, string instructions, string transcript)
    {
        Dictionary<string, object?> Plain() => new()
        {
            ["model"] = model,
            ["max_tokens"] = 16000,
            ["system"] = instructions,
            ["messages"] = new[] { new Dictionary<string, object?> { ["role"] = "user", ["content"] = $"Transcript:\n{transcript}" } },
        };
        return
        [
            new Dictionary<string, object?>(Plain()) { ["output_config"] = new Dictionary<string, object?> { ["effort"] = "low" } },
            Plain(),
        ];
    }

    private bool SendsChatTemplateHints => Settings.ServicePreset(AIPurpose.Summary).Place != AIPresetPlace.Cloud;

    private async Task<string> CompleteAsync(Dictionary<string, object?> body, CancellationToken cancellation)
    {
        var api = Api;
        var path = api == AIPresetAPI.Anthropic ? "v1/messages" : "v1/chat/completions";
        if (ServerAddress.Endpoint(path, Settings.Server) is not { } url) throw SummaryError.BadServerURL();
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new ByteArrayContent(Encoding.UTF8.GetBytes(JsonText.Compact(body))),
        };
        request.Content.Headers.TryAddWithoutValidation("Content-Type", "application/json");
        request.Authorize(Settings.ApiKey, Settings.Provider, api, appVersion);

        var reply = await http.SendAsync(request, TimeSpan.FromSeconds(600), cancellation).ConfigureAwait(false);
        var json = JsonRead.Object(reply.Body);
        if (reply.Status != 200)
        {
            var error = json?.Obj("error");
            var detail = error?.Str("message") ?? JsonRead.TextPrefix(reply.Body, 300);
            if (Settings.Provider.EndsTrial(reply.Status, error)) throw SummaryError.TrialEnded(detail);
            appVersion.NoteRefusal(reply.Status);
            throw SummaryError.Server(reply.Status, detail);
        }
        if (WasCutOff(json)) throw SummaryError.CutOff();
        var content = api == AIPresetAPI.Anthropic ? MessagesText(json) : ChatCompletionText(json);
        return content is { Length: > 0 } ? content : throw SummaryError.EmptyAnswer();
    }

    private static bool WasCutOff(JsonElement? json) =>
        json?.Objs("choices")?.FirstOrDefault().Str("finish_reason") == "length" || json?.Str("stop_reason") == "max_tokens";

    private static string? ChatCompletionText(JsonElement? json) =>
        json?.Objs("choices") is { Count: > 0 } choices ? choices[0].Obj("message")?.Str("content") : null;

    private static string? MessagesText(JsonElement? json)
    {
        if (json?.Str("stop_reason") == "refusal") throw SummaryError.Declined();
        var blocks = json?.Objs("content") ?? [];
        return string.Concat(blocks.Where(block => block.Str("type") == "text").Select(block => block.Str("text")).OfType<string>());
    }

    public static string CallDateContext(DateTimeOffset recordedAt, LocalCalendar? calendar = null)
    {
        var local = calendar ?? LocalCalendar.Current;
        var recorded = local.WallClock(recordedAt).ToString("dddd yyyy-MM-dd 'at' HH:mm", CultureInfo.InvariantCulture);
        var start = local.StartOfDay(recordedAt);
        var days = Enumerable.Range(1, 21).Select(day =>
            local.WallClock(local.AddingDays(start, day)).ToString("ddd yyyy-MM-dd", CultureInfo.InvariantCulture));
        return $"The call was recorded on {recorded}. The days after it: {string.Join(", ", days)}.";
    }

    public static CallSummary Parse(string answer, DateTimeOffset? recordedAt = null)
    {
        var text = WithoutReasoning(answer);
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start >= 0 && start < end && JsonRead.Object(text[start..(end + 1)]) is { } answered)
        {
            var headline = (answered.Str("headline") ?? "").Trim();
            var summary = (answered.Str("summary") ?? "").Trim();
            if (headline.Length > 0 || summary.Length > 0)
            {
                var topic = (answered.Str("topic") ?? "").Trim().Trim('.');
                return new CallSummary(headline.Length == 0 ? FirstSentence(summary) : headline, summary.Length == 0 ? headline : summary)
                {
                    Topic = topic.Length == 0 ? null : topic,
                    Decisions = Decisions(answered.Member("decisions")),
                    Actions = Actions(answered.Member("actions"), recordedAt),
                    Tags = UniqueTags(TextItems(answered.Member("tags"))),
                    Agreements = Agreements(answered.Member("agreements"), recordedAt),
                    SpeakerNames = SpeakerNames(answered.Member("speakers")),
                };
            }
        }

        var prose = text.Replace("```json", "").Replace("```", "").Trim();
        if (prose.Length == 0) throw SummaryError.EmptyAnswer();
        if (prose.StartsWith('{')) throw SummaryError.CutOff();
        return new CallSummary(FirstSentence(prose), prose);
    }

    private static string WithoutReasoning(string answer)
    {
        const string opening = "<think>";
        const string closing = "</think>";
        var text = answer;
        while (text.IndexOf(opening, StringComparison.Ordinal) is >= 0 and var open
               && text.IndexOf(closing, open + opening.Length, StringComparison.Ordinal) is >= 0 and var close)
        {
            text = text.Remove(open, close + closing.Length - open);
        }
        var unfinished = text.IndexOf(opening, StringComparison.Ordinal);
        return unfinished < 0 ? text : text[..unfinished];
    }

    private static IEnumerable<string> TextItems(JsonElement? value) =>
        JsonRead.AsItems(value).Select(item => JsonRead.AsString(item)).OfType<string>()
            .Select(item => item.Trim()).Where(item => item.Length > 0);

    private static IEnumerable<JsonElement> Objects(JsonElement? value) =>
        JsonRead.AsItems(value).Where(item => item.ValueKind == JsonValueKind.Object);

    private static string? Trimmed(JsonElement? value, int limit)
    {
        var text = (JsonRead.AsString(value) ?? "").Trim().Prefix(limit);
        return text.Length == 0 ? null : text;
    }

    private static IReadOnlyDictionary<string, string> SpeakerNames(JsonElement? value)
    {
        var names = new Dictionary<string, string>();
        if (value is not { ValueKind: JsonValueKind.Object } labelled) return names;
        foreach (var member in labelled.EnumerateObject())
        {
            if (JsonRead.AsString(member.Value) is not { } given || Speaker.CleanName(given) is not { } name) continue;
            var lowered = name.Lowercased();
            if (NamePlaceholders.Contains(lowered) || lowered.StartsWith("speaker", StringComparison.Ordinal)) continue;
            names[member.Name.Trim()] = name;
        }
        return names.Count > 8 ? new Dictionary<string, string>() : names;
    }

    private static ValueList<Decision> Decisions(JsonElement? value)
    {
        var seen = new HashSet<string>();
        var decisions = new List<Decision>();
        foreach (var item in Objects(value))
        {
            if (Trimmed(item.Member("text"), 300) is not { } text || !seen.Add(text.Lowercased())) continue;
            decisions.Add(new Decision(text, Trimmed(item.Member("comment"), 300), OwnerOf(item.Member("proposed_by")),
                OwnerOf(item.Member("agreed_by")), Trimmed(item.Member("topic"), 40), TimestampSeconds(item.Member("at"))));
        }
        return decisions.Take(15).ToValueList();
    }

    private static ValueList<ActionItem> Actions(JsonElement? value, DateTimeOffset? recordedAt)
    {
        var seen = new HashSet<string>();
        var actions = new List<ActionItem>();
        foreach (var item in Objects(value))
        {
            if (Trimmed(item.Member("text"), 300) is not { } text || !seen.Add(text.Lowercased())) continue;
            var dueDate = DateOf(item.Member("due_date"), item.Member("due_weekday"), recordedAt);
            actions.Add(new ActionItem(text, OwnerOf(item.Member("owner")), Trimmed(item.Member("due"), 60),
                dueDate is { } due ? Agreement.DayOf(due) : null, Trimmed(item.Member("topic"), 40),
                TimestampSeconds(item.Member("at"))));
        }
        return actions.Take(25).ToValueList();
    }

    private static DateTimeOffset? DateOf(JsonElement? value, JsonElement? weekday, DateTimeOffset? notBefore)
    {
        if (Agreement.Date((JsonRead.AsString(value) ?? "").Trim()) is not { } given) return null;
        var date = Agreement.Moving(given, JsonRead.AsString(weekday) ?? "");
        if (notBefore is { } recordedAt && date < LocalCalendar.Current.StartOfDay(recordedAt)) return null;
        return date;
    }

    private static Owner? OwnerOf(JsonElement? value) =>
        JsonRead.AsString(value) is { } text ? OwnerExtensions.FromRawValue(text.Trim().Lowercased()) : null;

    private static ValueList<Agreement> Agreements(JsonElement? value, DateTimeOffset? recordedAt)
    {
        var seen = new HashSet<string>();
        var agreements = new List<Agreement>();
        foreach (var item in Objects(value))
        {
            if (Trimmed(item.Member("title"), 120) is not { } title
                || DateOf(item.Member("date"), item.Member("weekday"), recordedAt) is not { } date)
            {
                continue;
            }
            var time = item.Str("time") is { } given && Agreement.MinutesIntoDay(given) is { } minutes ? Agreement.TimeOf(minutes) : null;
            var agreement = new Agreement
            {
                RecordingId = 0,
                Title = title,
                Kind = (item.Str("kind") is { } kind ? AgreementRawValues.KindFromRawValue(kind.Lowercased()) : null)
                    ?? (time is null ? AgreementKind.Deadline : AgreementKind.Meeting),
                Owner = OwnerOf(item.Member("owner")),
                Day = Agreement.DayOf(date),
                Time = time,
                DurationMinutes = time is null ? null : DurationMinutes(item.Member("duration_minutes")),
                Quote = Trimmed(item.Member("quote"), 300),
                AtSeconds = TimestampSeconds(item.Member("at")),
            };
            if (seen.Add(agreement.DuplicateKey)) agreements.Add(agreement);
        }
        return agreements.Take(8).ToValueList();
    }

    private static int? DurationMinutes(JsonElement? value)
    {
        var minutes = JsonRead.AsDouble(value) is { } number
            ? (long)Math.Clamp(Math.Truncate(number), int.MinValue, int.MaxValue)
            : JsonRead.AsString(value) is { } text ? Strings.Integer(text.Trim()) : null;
        return minutes is { } given ? (int)Math.Min(Math.Max(given, 5), 480) : null;
    }

    private static double? TimestampSeconds(JsonElement? value)
    {
        if (JsonRead.AsDouble(value) is { } number) return Math.Max(number, 0);
        if (JsonRead.AsString(value) is not { } text) return null;
        var parts = text.Trim().Split(':', StringSplitOptions.RemoveEmptyEntries).Select(Strings.Integer).ToList();
        if (parts.Count is < 1 or > 3 || parts.Contains(null)) return null;
        return parts.Aggregate(0L, (total, part) => total * 60 + part!.Value);
    }

    private static ValueList<string> UniqueTags(IEnumerable<string> tags)
    {
        var seen = new HashSet<string>();
        return tags.Select(tag => tag.Prefix(24).TrimCharacters(character => character == '#' || Strings.IsWhitespace(character)))
            .Where(tag => tag.Length > 0 && seen.Add(tag.Lowercased()))
            .Take(3).ToValueList();
    }

    private static string FirstSentence(string text)
    {
        var sentence = Sentences.First(text).Trim();
        return sentence.Length == 0 ? text : sentence;
    }
}
