using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public sealed record TextHighlight(int Start, int Length, bool IsCurrent);

public sealed class SegmentRowModel(int index, TranscriptSegment segment, string speaker, int? speakerNumber, string? speakerName) : Observable
{
    private bool isSpoken;
    private IReadOnlyList<TextHighlight> highlights = [];

    public int Index { get; } = index;

    public double StartTime { get; } = segment.StartTime;

    public string Time { get; } = RecorderModel.Clock(TimeSpan.FromSeconds(segment.StartTime));

    public string PlayHint => L.T("Play from {0}", Time);

    public string Speaker { get; } = speaker;

    public bool IsMe { get; } = segment.Channel == TranscriptChannel.Me;

    public int? SpeakerNumber { get; } = speakerNumber;

    public string SpeakerName { get; } = speakerName ?? "";

    public bool CanRename => SpeakerNumber is not null;

    public string Text { get; } = segment.Text;

    public bool IsSpoken
    {
        get => isSpoken;
        set => Set(ref isSpoken, value);
    }

    public IReadOnlyList<TextHighlight> Highlights
    {
        get => highlights;
        set => Set(ref highlights, value);
    }
}

public sealed record OwnerNoteModel(string Before, string Name, string After, string Ink);

public sealed record DecisionRowModel(string Text, string? Comment, IReadOnlyList<OwnerNoteModel> Notes, double? AtSeconds)
{
    public bool HasComment => Comment is not null;

    public bool HasNotes => Notes.Count > 0;

    public bool HasTime => AtSeconds is not null;

    public string Time => AtSeconds is { } at ? RecorderModel.Clock(TimeSpan.FromSeconds(at)) : "";

    public string PlayHint => L.T("Play from {0}", Time);
}

public sealed record DecisionGroupModel(string? Topic, IReadOnlyList<DecisionRowModel> Rows)
{
    public bool HasTopic => Topic is not null;
}

public sealed record ActionRowModel(int Index, string Text, bool Done, string? Owner, string OwnerInk, string? Due, double? AtSeconds)
{
    public bool HasOwner => Owner is not null;

    public bool HasDue => Due is not null;

    public bool HasDetails => HasOwner || HasDue;

    public bool HasTime => AtSeconds is not null;

    public string Time => AtSeconds is { } at ? RecorderModel.Clock(TimeSpan.FromSeconds(at)) : "";

    public string PlayHint => L.T("Play from {0}", Time);

    public string DoneHint => Done ? L.T("Mark as not done") : L.T("Mark as done");

    public string DoneGlyph => Done ? "\uE73E" : "";
}

public sealed record ActionGroupModel(string? Topic, IReadOnlyList<ActionRowModel> Rows)
{
    public bool HasTopic => Topic is not null;
}

public sealed record AgreementRowModel(Agreement Agreement, string Glyph, string When, string? Error)
{
    public string Title => Agreement.Title;

    public string? Quote => Agreement.Quote is { } quote ? $"“{quote}”" : null;

    public bool HasQuote => Quote is not null;

    public bool HasTime => Agreement.AtSeconds is not null;

    public bool HasError => Error is not null;

    public bool IsAdded => Agreement.Status == AgreementStatus.Added;

    public bool IsOpen => !IsAdded;
}

public sealed partial class CallDetailViewModel : Observable
{
    private readonly LibraryViewModel owner;
    private readonly LibraryStore library;
    private readonly DispatcherTimer saveTimer;
    private IReadOnlyList<TranscriptSegment> segments = [];
    private IReadOnlyList<TranscriptMatch> matches = [];
    private Recording recording;
    private string shownTitle;
    private string title;
    private string notes;
    private string newTag = "";
    private bool addingTag;
    private string query = "";
    private int current;
    private int? spoken;
    private bool isPlaying;
    private bool following = true;
    private int actionFilter;
    private int transcriptRevision;
    private int agreementRevision;

    public CallDetailViewModel(LibraryViewModel owner, Recording recording, Dispatcher dispatcher)
    {
        this.owner = owner;
        library = owner.Library;
        this.recording = recording;
        shownTitle = recording.Heading;
        title = recording.Heading;
        notes = recording.Notes ?? "";
        saveTimer = new DispatcherTimer(TimeSpan.FromSeconds(0.8), DispatcherPriority.Background, (_, _) => Save(), dispatcher) { IsEnabled = false };
        transcriptRevision = library.TranscriptRevision;
        agreementRevision = library.AgreementRevision;
        LoadSegments();
        LoadAgreements();
        Rebuild();
    }

    public event Action<int, bool>? ScrollToSegment;

    public Action<double>? PlayFrom { get; set; }

    public LibraryViewModel Parent => owner;

    public Recording Recording => recording;

    public long? Id => recording.Id;

    public string FilePath => library.PathOf(recording);

    public ObservableCollection<SegmentRowModel> Segments { get; } = [];

    public ObservableCollection<AgreementRowModel> Agreements { get; } = [];

    public ObservableCollection<DecisionGroupModel> DecisionGroups { get; } = [];

    public ObservableCollection<ActionGroupModel> ActionGroups { get; } = [];

    public ObservableCollection<string> Tags { get; } = [];

    public ObservableCollection<string> TagSuggestions { get; } = [];

    public ObservableCollection<string> Points { get; } = [];

    public string Title
    {
        get => title;
        set
        {
            if (Set(ref title, value ?? "")) SaveSoon();
        }
    }

    public string Notes
    {
        get => notes;
        set
        {
            if (Set(ref notes, value ?? "")) SaveSoon();
        }
    }

    public string TitlePrompt => recording.SummaryTopic ?? recording.ChannelName;

    public string ChannelLine => recording.Heading == recording.ChannelName ? "" : recording.ChannelName;

    public string When => DayText.Title(recording.StartedAt) + ", " + DateText.ShortTime(recording.StartedAt);

    public string Duration => recording.DurationShort;

    public CallState State { get; private set; }

    public bool IsProcessing => State == CallState.Processing;

    public bool IsPlayable => !IsProcessing;

    public bool HasSummary { get; private set; }

    public bool ShowsOffer { get; private set; }

    public bool ShowsProgress { get; private set; }

    public string SummaryText => recording.SummaryLong ?? "";

    public bool HasPoints => Points.Count > 0;

    public string? SummaryError => Error(library.SummaryErrors);

    public bool HasSummaryError => SummaryError is not null;

    public bool CanRedo => library.AI.Service != AIService.Off;

    public bool HasDecisions => DecisionGroups.Count > 0;

    public bool HasActions => ActionGroups.Count > 0 || (recording.SummaryActions?.Count ?? 0) > 0;

    public bool ActionsAreSplit { get; private set; }

    public string ActionsDone { get; private set; } = "";

    public int ActionFilter
    {
        get => actionFilter;
        set
        {
            if (Set(ref actionFilter, value)) RebuildActions();
        }
    }

    public bool ShowsAllActions
    {
        get => actionFilter == 0;
        set
        {
            if (value) ActionFilter = 0;
        }
    }

    public bool ShowsYourActions
    {
        get => actionFilter == 1;
        set
        {
            if (value) ActionFilter = 1;
        }
    }

    public bool ShowsTheirActions
    {
        get => actionFilter == 2;
        set
        {
            if (value) ActionFilter = 2;
        }
    }

    public bool HasAgreements => Agreements.Count > 0;

    public string ProgressTitle => State == CallState.Transcribing ? L.T("Transcribing…") : L.T("Summarizing…");

    public string ProgressDetail => State == CallState.Transcribing
        ? L.T("The transcript, summary and tags appear here in a few minutes; a long call takes longer. You can keep working or quit: the app picks the result up when it is back.")
        : L.T("The summary and tags appear here in a moment.");

    private bool IsOff => library.AI.Service == AIService.Off;

    private bool HasTranscriptDone => recording.TranscriptStatus == TranscriptStatus.Done;

    private bool OffersFree => !HasTranscriptDone && library.OffersFreeTranscript;

    private bool OfferIsOff => IsOff && !OffersFree;

    public string OfferTitle => OfferIsOff ? L.T("Transcripts are off") : HasTranscriptDone ? L.T("No summary yet") : L.T("Not transcribed yet");

    public string OfferDetail => OfferIsOff
        ? L.T("Choose a service to get transcripts, summaries and tags.")
        : L.T("Get a transcript showing who said what, a short summary and tags.");

    public string OfferButton => OffersFree ? L.T("Transcribe Free")
        : OfferIsOff ? L.T("Set Up…")
        : HasTranscriptDone ? L.T("Summarize") : L.T("Transcribe & Summarize");

    public string? OfferError => Error(library.TranscriptionErrors) ?? Error(library.SummaryErrors);

    public bool HasOfferError => OfferError is not null;

    public bool HasTranscript => Segments.Count > 0;

    public bool HasNoTranscript => !HasTranscript;

    public string TranscribeMenuTitle => HasTranscriptDone ? L.T("Transcribe Again") : L.T("Transcribe");

    public string SummarizeMenuTitle => recording.SummaryLong is null ? L.T("Summarize") : L.T("Summarize Again");

    public bool CanTranscribe => !IsOff;

    public bool CanSummarize => !IsOff && HasTranscriptDone;

    public bool CanExport => HasTranscriptDone;

    public bool ShowsSubmission => library.AI.Submission.IsOn;

    public bool IsSubmitted => recording.SubmissionStatus == SubmissionStatus.Done;

    public string SubmissionNote => recording.SubmissionStatus switch
    {
        SubmissionStatus.Pending => L.T("Submitting…"),
        SubmissionStatus.Done => L.T("Submitted {0}", (recording.SubmittedAt ?? recording.StartedAt).LocalDateTime.ToString("g", CultureInfo.CurrentCulture)),
        _ => "",
    };

    public string SubmissionFailure =>
        recording.SubmissionStatus == SubmissionStatus.Failed ? recording.SubmissionError ?? "" : "";

    public bool OffersSubmit => recording.SubmissionStatus is SubmissionStatus.None or SubmissionStatus.Failed;

    public string SubmitTitle => recording.SubmissionStatus == SubmissionStatus.Failed ? L.T("Submit Again") : L.T("Submit");

    public bool CanSubmit => library.CanSubmit(recording);

    public string NewTag
    {
        get => newTag;
        set
        {
            if (Set(ref newTag, value ?? "")) RebuildSuggestions();
        }
    }

    public bool AddingTag
    {
        get => addingTag;
        set
        {
            if (!Set(ref addingTag, value) || !value) return;
            NewTag = "";
            RebuildSuggestions();
        }
    }

    public string Query
    {
        get => query;
        set
        {
            if (!Set(ref query, value ?? "")) return;
            FindMatches();
            if (matches.Count > 0) Reveal();
        }
    }

    public bool IsSearchingTranscript => Query.Trim().Length > 0;

    public string MatchText => matches.Count == 0 ? L.T("No matches") : L.T("{0} of {1}", current + 1, matches.Count);

    public bool ShowsFollowButton => isPlaying && !following && spoken is not null;

    public void Update(Recording updated)
    {
        var headingChanged = updated.Heading != recording.Heading;
        recording = updated;
        if (headingChanged && title == shownTitle)
        {
            title = updated.Heading;
            shownTitle = updated.Heading;
            Changed(nameof(Title));
        }
        if (library.TranscriptRevision != transcriptRevision)
        {
            transcriptRevision = library.TranscriptRevision;
            LoadSegments();
            LoadAgreements();
        }
        else if (Segments.Count == 0 || SpeakersChanged())
        {
            LoadSegments();
        }
        if (library.AgreementRevision != agreementRevision)
        {
            agreementRevision = library.AgreementRevision;
        }
        LoadAgreements();
        Rebuild();
    }

    public void Close()
    {
        Save();
        saveTimer.Stop();
    }

    public void Save()
    {
        saveTimer.Stop();
        if (library.Recordings.FirstOrDefault(listed => listed.Id == recording.Id) is not { } stored) return;
        var updated = stored;
        var typed = title.Trim();
        if (typed != shownTitle)
        {
            updated = updated with { Title = typed.Length == 0 || typed == (stored.SummaryTopic ?? stored.ChannelName) ? null : typed };
            shownTitle = typed.Length == 0 ? stored.Heading : typed;
        }
        updated = updated with { Notes = notes.Length == 0 ? null : notes };
        if (updated != stored) library.Save(updated);
    }

    public void Play(double time)
    {
        following = true;
        PlayFrom?.Invoke(time);
        Changed(nameof(ShowsFollowButton));
    }

    public void Playback(double time, bool playing)
    {
        if (playing != isPlaying)
        {
            isPlaying = playing;
            if (playing)
            {
                following = true;
                Scroll(spoken, center: false);
            }
        }
        var line = time > 0 || playing ? TranscriptSearch.SpokenSegment(time, segments) : null;
        if (line != spoken)
        {
            if (spoken is { } old && old < Segments.Count) Segments[old].IsSpoken = false;
            spoken = line;
            if (line is { } now && now < Segments.Count) Segments[now].IsSpoken = true;
            if (following && isPlaying) Scroll(line, center: false);
        }
        Changed(nameof(ShowsFollowButton));
    }

    public void UserScrolled()
    {
        if (!isPlaying || !following) return;
        following = false;
        Changed(nameof(ShowsFollowButton));
    }

    public void Follow()
    {
        following = true;
        Scroll(spoken, center: false);
        Changed(nameof(ShowsFollowButton));
    }

    public void Step(int by)
    {
        if (matches.Count == 0) return;
        current = (current + by + matches.Count) % matches.Count;
        ShowHighlights();
        Reveal();
    }

    public void RunOffer()
    {
        if (OffersFree) library.TrialPrompt = new TrialPrompt(recording.Id);
        else if (OfferIsOff) owner.OpenSettings(SettingsTab.AI);
        else if (HasTranscriptDone) owner.Summarize(recording);
        else owner.Transcribe(recording, summarizeAfter: true);
    }

    public void Redo() => owner.Summarize(recording);

    public void AddTag(string tag)
    {
        library.AddTag(tag, recording);
        AddingTag = false;
    }

    public void RemoveTag(string tag) => library.RemoveTag(tag, recording);

    public void SetSpeakerName(int number, string name) => library.SetSpeakerName(name, number, recording);

    public void SetActionDone(ActionRowModel action) => library.SetAction(action.Index, !action.Done, recording);

    public void CopyDecisions() =>
        Clipboard.SetText(string.Join("\n", (recording.SummaryDecisions ?? []).Select(decision => decision.Markdown)));

    public string ActionsList => string.Join("\n", ShownActions().Select(entry => entry.Item.Markdown));

    public string ShareTitle => recording.TitleOrChannel;

    public void CopyActions() => Clipboard.SetText(ActionsList);

    public void AddToCalendar(Agreement edited, CalendarDestination destination) =>
        library.AddToCalendar(edited, recording, destination);

    public void Dismiss(AgreementRowModel row) => library.Dismiss(row.Agreement);

    private void SaveSoon()
    {
        saveTimer.Stop();
        saveTimer.Start();
    }

    private string? Error(IReadOnlyDictionary<long, string> errors) =>
        recording.Id is { } id ? errors.GetValueOrDefault(id) : null;

    private bool SpeakersChanged() =>
        Segments.Count == segments.Count && segments.Zip(Segments).Any(pair => SpeakerText(pair.First) != pair.Second.Speaker);

    private string SpeakerText(TranscriptSegment segment) => segment.Channel == TranscriptChannel.Me
        ? L.T("You")
        : recording.SpeakerLabel(segment, localized: true) ?? L.T("Them");

    private void LoadSegments()
    {
        segments = library.Segments(recording);
        Segments.Clear();
        for (var index = 0; index < segments.Count; index++)
        {
            var segment = segments[index];
            var speaker = recording.SpeakerOf(segment);
            Segments.Add(new SegmentRowModel(index, segment, SpeakerText(segment), speaker?.Number, speaker?.Name));
        }
        spoken = null;
        FindMatches();
        ChangedAll(nameof(HasTranscript), nameof(HasNoTranscript));
    }

    private void LoadAgreements()
    {
        Agreements.Clear();
        foreach (var agreement in library.Agreements(recording))
        {
            var glyph = agreement.Kind switch
            {
                AgreementKind.Meeting => Glyph.Person,
                AgreementKind.Deadline => Glyph.Clock,
                _ => Glyph.Bell,
            };
            var error = agreement.Id is { } id ? library.AgreementErrors.GetValueOrDefault(id) : null;
            Agreements.Add(new AgreementRowModel(agreement, glyph, WhenOf(agreement), error));
        }
        Changed(nameof(HasAgreements));
    }

    private static string WhenOf(Agreement agreement)
    {
        if (agreement.Start is not { } start) return agreement.Day;
        var local = LocalCalendar.Current.WallClock(start);
        var parts = new List<string> { local.ToString("ddd, d MMM yyyy", CultureInfo.CurrentCulture) };
        if (!agreement.IsAllDay)
        {
            parts.Add(DateText.ShortTime(start));
            parts.Add(Recording.MinutesText((agreement.DurationMinutes ?? Agreement.DefaultMinutes) * 60));
        }
        if (agreement.Owner is { } owner) parts.Add(owner.Label());
        return string.Join(" · ", parts);
    }

    private void Rebuild()
    {
        State = CallStates.Of(recording, library);
        HasSummary = State == CallState.Summarized && recording.SummaryLong is not null;
        ShowsProgress = !HasSummary && State is CallState.Transcribing or CallState.Summarizing;
        ShowsOffer = !HasSummary && !ShowsProgress && State != CallState.Processing;

        Replace(Tags, recording.Tags);
        Replace(Points, recording.SummaryPoints ?? []);

        DecisionGroups.Clear();
        if (HasSummary && recording.SummaryDecisions is { Count: > 0 } decisions)
        {
            foreach (var group in TopicGroup.Grouping(decisions, decision => decision.Topic))
            {
                DecisionGroups.Add(new DecisionGroupModel(Upper(group.Topic), [.. group.Entries.Select(entry => DecisionRow(entry.Item))]));
            }
        }
        RebuildActions();
        RebuildSuggestions();
        ChangedAll(nameof(Recording), nameof(TitlePrompt), nameof(ChannelLine), nameof(When), nameof(Duration), nameof(State),
            nameof(IsProcessing), nameof(IsPlayable), nameof(HasSummary), nameof(ShowsOffer), nameof(ShowsProgress), nameof(SummaryText),
            nameof(HasPoints), nameof(SummaryError), nameof(HasSummaryError), nameof(CanRedo), nameof(HasDecisions),
            nameof(ProgressTitle), nameof(ProgressDetail), nameof(OfferTitle), nameof(OfferDetail), nameof(OfferButton),
            nameof(OfferError), nameof(HasOfferError), nameof(TranscribeMenuTitle), nameof(SummarizeMenuTitle),
            nameof(CanTranscribe), nameof(CanSummarize), nameof(CanExport), nameof(FilePath),
            nameof(ShowsSubmission), nameof(IsSubmitted), nameof(SubmissionNote), nameof(SubmissionFailure), nameof(OffersSubmit),
            nameof(SubmitTitle), nameof(CanSubmit));
    }

    private static string? Upper(string? topic) => topic?.ToUpper(CultureInfo.CurrentCulture);

    private static DecisionRowModel DecisionRow(Decision decision)
    {
        var notes = new List<OwnerNoteModel>();
        if (decision.ProposedBy is { } proposed) notes.Add(OwnerNote(L.T("Suggested by {0}", "\u0001"), proposed));
        if (decision.AgreedBy is { } agreed) notes.Add(OwnerNote(L.T("Agreed by {0}", "\u0001"), agreed));
        return new DecisionRowModel(decision.Text, decision.Comment, notes, decision.AtSeconds);
    }

    private static OwnerNoteModel OwnerNote(string pattern, Owner owner)
    {
        var parts = pattern.Split('\u0001', 2);
        return new OwnerNoteModel(parts[0], owner.Label(), parts.Length > 1 ? parts[1] : "", Ink(owner));
    }

    private static string Ink(Owner? owner) => owner switch
    {
        Owner.You => "You",
        Owner.Them => "Them",
        _ => "Ink",
    };

    private IEnumerable<(int Index, ActionItem Item)> ShownActions()
    {
        var actions = recording.SummaryActions ?? [];
        var filter = ActionsAreSplit ? actionFilter : 0;
        return actions.Select((item, index) => (index, item)).Where(entry => Includes(filter, entry.item));
    }

    private static bool Includes(int filter, ActionItem action) => filter switch
    {
        1 => action.Owner is Owner.You or Owner.Both,
        2 => action.Owner is Owner.Them or Owner.Both,
        _ => true,
    };

    private void RebuildActions()
    {
        var actions = HasSummary ? recording.SummaryActions ?? [] : [];
        ActionsAreSplit = actions.Any(action => action.Owner == Owner.You) && actions.Any(action => action.Owner == Owner.Them);
        var filter = ActionsAreSplit ? actionFilter : 0;
        ActionsDone = L.T("{0} of {1} done", actions.Count(action => action.Done), actions.Count);
        ActionGroups.Clear();
        foreach (var group in TopicGroup.Grouping(actions, action => action.Topic, action => Includes(filter, action)))
        {
            ActionGroups.Add(new ActionGroupModel(Upper(group.Topic), [.. group.Entries.Select(entry => new ActionRowModel(
                entry.Index, entry.Item.Text, entry.Item.Done, entry.Item.Owner?.Label(), Ink(entry.Item.Owner), DueOf(entry.Item),
                entry.Item.AtSeconds))]));
        }
        ChangedAll(nameof(HasActions), nameof(ActionsAreSplit), nameof(ActionsDone), nameof(ShowsAllActions), nameof(ShowsYourActions),
            nameof(ShowsTheirActions));
    }

    private static string? DueOf(ActionItem action)
    {
        if (action.Due is not null) return action.Due;
        if (action.DueDate is not { } day || Agreement.Date(day) is not { } date) return null;
        return LocalCalendar.Current.WallClock(date).ToString("ddd, d MMM", CultureInfo.CurrentCulture);
    }

    private void RebuildSuggestions()
    {
        var typed = newTag.Trim();
        var suggestions = library.AllTags
            .Where(tag => !recording.Tags.Contains(tag) && (typed.Length == 0 || tag.Contains(typed, StringComparison.CurrentCultureIgnoreCase)))
            .Take(8);
        Replace(TagSuggestions, suggestions);
    }

    private void FindMatches()
    {
        matches = TranscriptSearch.Matches(query, segments);
        var from = spoken ?? 0;
        var first = matches.Select((match, index) => (match, index)).FirstOrDefault(pair => pair.match.Segment >= from);
        current = matches.Count > 0 && first.match is not null ? first.index : 0;
        ShowHighlights();
        Changed(nameof(IsSearchingTranscript));
    }

    private void ShowHighlights()
    {
        var bySegment = matches.Select((match, number) => (match, number)).ToLookup(pair => pair.match.Segment);
        foreach (var row in Segments)
        {
            row.Highlights = [.. bySegment[row.Index].Select(pair => new TextHighlight(pair.match.Start, pair.match.Length, pair.number == current))];
        }
        Changed(nameof(MatchText));
    }

    private void Reveal()
    {
        following = false;
        Scroll(matches[current].Segment, center: true);
        Changed(nameof(ShowsFollowButton));
    }

    private void Scroll(int? line, bool center)
    {
        if (line is { } index) ScrollToSegment?.Invoke(index, center);
    }

    private static void Replace<T>(ObservableCollection<T> collection, IEnumerable<T> items)
    {
        var wanted = items.ToList();
        if (collection.SequenceEqual(wanted)) return;
        collection.Clear();
        foreach (var item in wanted) collection.Add(item);
    }
}
