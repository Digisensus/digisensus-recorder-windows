using DigisensusRecorder.Capture;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public sealed class AppRulesViewModel : Observable
{
    private readonly CallRules rules;
    private IReadOnlyList<AppRuleRow> rows = [];

    public AppRulesViewModel(CallRules rules)
    {
        this.rules = rules;
        rules.Changed += Refresh;
        Refresh();
    }

    public IReadOnlyList<string> Policies { get; } = [L.T("Ask"), L.T("Record"), L.T("Don't record")];

    public int PolicyIndex
    {
        get => (int)rules.NewApps;
        set
        {
            if (value >= 0) rules.NewApps = (NewAppPolicy)value;
        }
    }

    public IReadOnlyList<AppRuleRow> Rows
    {
        get => rows;
        private set => Set(ref rows, value);
    }

    private void Refresh()
    {
        Changed(nameof(PolicyIndex));
        var listed = rules.Listed();
        if (!listed.SequenceEqual(rows.Select(row => row.Rule))) Rows = [.. listed.Select(rule => new AppRuleRow(rule, rules))];
    }
}

public sealed class AppRuleRow(AppRule rule, CallRules rules) : Observable
{
    public AppRule Rule { get; private set; } = rule;

    public string Name => Recording.SourceTitle(Rule.Name);

    public string Detail => CallDetector.IsBrowser(Rule.Key) ? L.T("When the website isn't known")
        : Rule.LastUsed is { } used ? L.T("Last used {0}", used.LocalDateTime.ToString("d", System.Globalization.CultureInfo.CurrentCulture))
        : L.T("Not used yet");

    public string Symbol => Rule.Key.StartsWith(WebCalls.KeyPrefix, StringComparison.Ordinal) ? Glyph.Globe
        : Rule.Key == "Phone" ? Glyph.Phone : Glyph.Microphone;

    public IReadOnlyList<string> Choices { get; } = [L.T("Record"), L.T("Don't record")];

    public int ChoiceIndex
    {
        get => (int)Rule.Choice;
        set
        {
            if (value < 0 || value == (int)Rule.Choice) return;
            Rule = Rule with { Choice = (RecordingChoice)value };
            rules.Set(Rule.Choice, Rule);
            Changed();
        }
    }
}
