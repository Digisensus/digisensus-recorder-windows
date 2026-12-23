using System.Text;
using System.Text.Json;

namespace DigisensusRecorder.Core;

public sealed class CallRules
{
    private const string RulesKey = "appRules";
    private const string NewAppsKey = "newAppPolicy";

    private readonly ISettingsStore settings;
    private readonly List<AppRule> saved;
    private NewAppPolicy newApps;

    public CallRules(ISettingsStore settings)
    {
        this.settings = settings;
        saved = [.. (JsonRead.AsObjects(settings.Get(RulesKey)) ?? []).Select(Read).OfType<AppRule>()];
        newApps = Named<NewAppPolicy>(settings.GetString(NewAppsKey)) ?? NewAppPolicy.Ask;
    }

    public event Action? Changed;

    public NewAppPolicy NewApps
    {
        get => newApps;
        set
        {
            if (newApps == value) return;
            newApps = value;
            settings.Set(NewAppsKey, Text(value));
            Changed?.Invoke();
        }
    }

    public IReadOnlyList<AppRule> Listed() =>
        [.. saved.OrderByDescending(rule => rule.LastUsed ?? DateTimeOffset.MinValue).ThenBy(rule => rule.Name, StringComparer.CurrentCultureIgnoreCase)];

    public RecordingChoice? ChoiceFor(CallIdentity call)
    {
        if (saved.Find(rule => rule.Key == call.Key) is { } rule) return rule.Choice;
        return call.Usual ?? newApps switch
        {
            NewAppPolicy.Record => RecordingChoice.Record,
            NewAppPolicy.Ignore => RecordingChoice.Never,
            _ => null,
        };
    }

    public CallIdentity? Continuation(CallIdentity current, IReadOnlyList<CallIdentity> calls)
    {
        var found = calls.FirstOrDefault(call => string.Equals(call.App, current.App, StringComparison.OrdinalIgnoreCase));
        if (found is null) return null;
        if (found.Key == current.Key || found.Usual != RecordingChoice.Record) return current;
        return ChoiceFor(found) == RecordingChoice.Record ? found : null;
    }

    public void NoteUse(CallIdentity call, DateTimeOffset when) =>
        Save(call.Rule(ChoiceFor(call) ?? RecordingChoice.Never) with { LastUsed = when });

    public void Set(RecordingChoice choice, AppRule rule) =>
        Save((saved.Find(known => known.Key == rule.Key) ?? rule) with { Choice = choice });

    private void Save(AppRule rule)
    {
        var index = saved.FindIndex(known => known.Key == rule.Key);
        if (index >= 0) saved[index] = rule;
        else saved.Add(rule);
        settings.Set(RulesKey, JsonRead.Parse(Encoding.UTF8.GetBytes(JsonText.Compact(saved.Select(Written)))) ?? default);
        Changed?.Invoke();
    }

    private static Dictionary<string, object?> Written(AppRule rule) => JsonText.WithoutNulls(
        ("key", rule.Key), ("name", rule.Name), ("app", rule.App),
        ("lastUsed", rule.LastUsed?.ToUnixTimeSeconds()), ("choice", Text(rule.Choice)));

    private static AppRule? Read(JsonElement rule) =>
        rule.Str("key") is { } key && rule.Str("name") is { } name && Named<RecordingChoice>(rule.Str("choice")) is { } choice
            ? new AppRule(key, name, rule.Str("app"),
                rule.Int("lastUsed") is { } seconds ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null, choice)
            : null;

    private static string Text<T>(T value) where T : struct, Enum => value.ToString().ToLowerInvariant();

    private static T? Named<T>(string? text) where T : struct, Enum =>
        Enum.TryParse<T>(text, ignoreCase: true, out var value) && Enum.IsDefined(value) ? value : null;
}
