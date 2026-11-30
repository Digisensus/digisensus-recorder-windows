using System.Text.Json;

namespace DigisensusRecorder.Core;

internal static class DatabaseJson
{
    public static string Strings(IEnumerable<string> values) => JsonText.Compact(values);

    public static string Decisions(IEnumerable<Decision> decisions) => JsonText.Compact(decisions.Select(decision => JsonText.WithoutNulls(
        ("text", decision.Text), ("comment", decision.Comment), ("proposedBy", decision.ProposedBy?.RawValue()),
        ("agreedBy", decision.AgreedBy?.RawValue()), ("topic", decision.Topic), ("atSeconds", decision.AtSeconds))));

    public static string Actions(IEnumerable<ActionItem> actions) => JsonText.Compact(actions.Select(action => JsonText.WithoutNulls(
        ("text", action.Text), ("owner", action.Owner?.RawValue()), ("due", action.Due), ("dueDate", action.DueDate),
        ("topic", action.Topic), ("atSeconds", action.AtSeconds), ("done", action.Done))));

    public static string Speakers(IEnumerable<Speaker> speakers) => JsonText.Compact(speakers.Select(speaker => JsonText.WithoutNulls(
        ("number", speaker.Number), ("name", speaker.Name), ("namedByYou", speaker.NamedByYou))));

    public static ValueList<string> ReadStrings(string json) =>
        Items(json).Select(item => JsonRead.AsString(item) ?? throw Unreadable("a text")).ToValueList();

    public static ValueList<Decision> ReadDecisions(string json) => Items(json).Select(item => new Decision(
        Required(item.Str("text"), "text"), OptionalText(item, "comment"), OptionalOwner(item, "proposedBy"),
        OptionalOwner(item, "agreedBy"), OptionalText(item, "topic"), item.Num("atSeconds"))).ToValueList();

    public static ValueList<ActionItem> ReadActions(string json) => Items(json).Select(item => new ActionItem(
        Required(item.Str("text"), "text"), OptionalOwner(item, "owner"), OptionalText(item, "due"), OptionalText(item, "dueDate"),
        OptionalText(item, "topic"), item.Num("atSeconds"), Required(item.Flag("done"), "done"))).ToValueList();

    public static ValueList<Speaker> ReadSpeakers(string json) => Items(json).Select(item => new Speaker(
        (int)Required(item.Int("number"), "number"), OptionalText(item, "name"), Required(item.Flag("namedByYou"), "namedByYou"))).ToValueList();

    private static IReadOnlyList<JsonElement> Items(string json) =>
        JsonRead.Parse(System.Text.Encoding.UTF8.GetBytes(json)) is { ValueKind: JsonValueKind.Array } array
            ? JsonRead.AsItems(array)
            : throw Unreadable("a list");

    private static string? OptionalText(JsonElement item, string key) => item.Member(key) switch
    {
        null or { ValueKind: JsonValueKind.Null } => null,
        var value => JsonRead.AsString(value) ?? throw Unreadable(key),
    };

    private static Owner? OptionalOwner(JsonElement item, string key) =>
        OptionalText(item, key) is { } rawValue ? OwnerExtensions.FromRawValue(rawValue) ?? throw Unreadable(key) : null;

    private static T Required<T>(T? value, string key) where T : struct => value ?? throw Unreadable(key);

    private static string Required(string? value, string key) => value ?? throw Unreadable(key);

    private static JsonException Unreadable(string what) => new($"A stored list has no readable {what}.");
}
