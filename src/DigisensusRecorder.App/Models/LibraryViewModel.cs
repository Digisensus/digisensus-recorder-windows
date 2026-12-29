using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using DigisensusRecorder.Core;
using Microsoft.Win32;

namespace DigisensusRecorder.App;

public enum ListMode
{
    Day,
    All,
}

public enum DetailTab
{
    Summary,
    Transcript,
    Notes,
}

public enum SettingsTab
{
    General,
    AI,
    Submission,
    Advanced,
    License,
}

public abstract class ListRow : Observable;

public sealed class DayHeaderRow(string title) : ListRow
{
    public string Title { get; } = title;
}

public sealed class CallRowModel(Recording recording, string when, string line, string lineKind, string? snippet) : ListRow
{
    private bool isSelected;

    public Recording Recording { get; } = recording;

    public long Id => Recording.RowID;

    public string Title => Recording.TitleOrChannel;

    public bool IsPhone => Recording.IsPhoneCall;

    public string When { get; } = when;

    public string Line { get; } = line;

    public string LineKind { get; } = lineKind;

    public string? Snippet { get; } = snippet;

    public bool HasSnippet => Snippet is not null;

    public IReadOnlyList<string> Tags { get; } = [.. recording.Tags.Take(3)];

    public bool HasTags => Tags.Count > 0;

    public bool IsSelected
    {
        get => isSelected;
        set => Set(ref isSelected, value);
    }
}

public sealed record DayCellModel(
    DateOnly Date, string Day, bool InMonth, IReadOnlyList<int> Dots, bool HasCalls, bool IsToday, bool IsFuture, bool IsSelected, string Label);

public sealed record FilterChipModel(string Key, string Title, string Count, bool IsOn, bool IsTag);

public sealed partial class LibraryViewModel : Observable
{
    private static readonly string[] SourceOrder =
        ["Phone", "FaceTime", "WhatsApp", "Viber", "Telegram", "Signal", "Zoom", "Meet", "Teams", "Slack"];

    private readonly LibraryStore library;
    private readonly Dispatcher dispatcher;
    private readonly WindowsShell shell = new();
    private readonly HashSet<string> sourceFilter = [];
    private readonly HashSet<string> tagFilter = [];
    private string searchText = "";
    private long? selection;
    private ListMode listMode = ListMode.Day;
    private DateOnly calendarMonth = ArchiveCalendar.StartOfMonth(DateOnly.FromDateTime(DateTime.Now));
    private DateOnly selectedDay = DateOnly.FromDateTime(DateTime.Now);
    private bool showingLive;
    private DetailTab detailTab = DetailTab.Summary;
    private CallDetailViewModel? detail;
    private DateTimeOffset? followNewestUntil;
    private long? newest;
    private bool refreshPending;

    public LibraryViewModel(LibraryStore library, RecorderModel recorder, Dispatcher dispatcher)
    {
        this.library = library;
        this.dispatcher = dispatcher;
        Recorder = recorder;
        library.Changed += RefreshSoon;
        library.Account.Changed += RefreshSoon;
        library.AI.Changed += RefreshSoon;
        recorder.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(RecorderModel.IsRecording))
            {
                RecordingChanged();
                Changed(nameof(DevicesHint));
            }
            if (change.PropertyName is nameof(RecorderModel.Elapsed) or nameof(RecorderModel.CurrentCall)) ChangedAll(nameof(LiveTitle), nameof(LiveStatus), nameof(LiveHint));
        };
        newest = library.Recordings.FirstOrDefault()?.Id;
        ShowLatestDay();
    }

    public RecorderModel Recorder { get; }

    public string DevicesHint => Recorder.IsRecording
        ? L.T("Inputs can be changed after this recording")
        : L.T("Choose your microphone and the other side");

    public LibraryStore Library => library;

    public TrialPrompt? TrialPrompt => library.TrialPrompt;

    public Action<SettingsTab> OpenSettings { get; set; } = _ => { };

    public Action<Recording>? WillTrash { get; set; }

    public ObservableCollection<ListRow> Rows { get; } = [];

    public ObservableCollection<DayCellModel> Days { get; } = [];

    public ObservableCollection<FilterChipModel> SourceChips { get; } = [];

    public ObservableCollection<FilterChipModel> TagChips { get; } = [];

    public IReadOnlyList<string> WeekdaySymbols { get; } = ArchiveCalendar.WeekdaySymbols();

    public string SearchText
    {
        get => searchText;
        set
        {
            if (Set(ref searchText, value ?? "")) Refresh();
        }
    }

    public bool IsSearching => SearchText.Trim().Length > 0;

    public bool IsNotSearching => !IsSearching;

    public long? Selection
    {
        get => selection;
        set
        {
            if (selection == value) return;
            selection = value;
            if (value is not null) ShowingLive = false;
            Changed();
            ShowSelection();
        }
    }

    public ListMode ListMode => listMode;

    public bool ShowsDay
    {
        get => listMode == ListMode.Day;
        set
        {
            if (value) Select(selectedDay);
        }
    }

    public bool ShowsAll
    {
        get => listMode == ListMode.All;
        set
        {
            if (value) ShowAll();
        }
    }

    public bool ShowingLive
    {
        get => showingLive;
        set
        {
            if (!Set(ref showingLive, value)) return;
            ShowSelection();
            ChangedAll(nameof(ShowsLiveView), nameof(ShowsDetail), nameof(ShowsNoSelection));
        }
    }

    public DetailTab DetailTab
    {
        get => detailTab;
        set
        {
            if (Set(ref detailTab, value)) ChangedAll(nameof(ShowsSummaryTab), nameof(ShowsTranscriptTab), nameof(ShowsNotesTab));
        }
    }

    public bool ShowsSummaryTab
    {
        get => detailTab == DetailTab.Summary;
        set
        {
            if (value) DetailTab = DetailTab.Summary;
        }
    }

    public bool ShowsTranscriptTab
    {
        get => detailTab == DetailTab.Transcript;
        set
        {
            if (value) DetailTab = DetailTab.Transcript;
        }
    }

    public bool ShowsNotesTab
    {
        get => detailTab == DetailTab.Notes;
        set
        {
            if (value) DetailTab = DetailTab.Notes;
        }
    }

    public CallDetailViewModel? Detail
    {
        get => detail;
        private set
        {
            if (ReferenceEquals(detail, value)) return;
            detail?.Close();
            detail = value;
            Changed();
            ChangedAll(nameof(ShowsLiveView), nameof(ShowsDetail), nameof(ShowsNoSelection));
        }
    }

    public bool ShowsLiveView => ShowingLive && Recorder.IsRecording;

    public bool ShowsDetail => !ShowsLiveView && Detail is not null;

    public bool ShowsNoSelection => !ShowsLiveView && Detail is null;

    public bool IsFiltering => sourceFilter.Count > 0 || tagFilter.Count > 0;

    public bool HasSources => SourceChips.Count > 0;

    public bool HasNoSources => !HasSources;

    public bool HasTags => TagChips.Count > 0;

    public string MonthName => calendarMonth.ToString("MMMM", CultureInfo.CurrentCulture);

    public string MonthYear => calendarMonth.ToString("yyyy", CultureInfo.CurrentCulture);

    public string ListTitle { get; private set; } = "";

    public string ListSubtitle { get; private set; } = "";

    public bool ListIsEmpty { get; private set; }

    public string EmptyTitle { get; private set; } = "";

    public string EmptyDetail { get; private set; } = "";

    public bool ShowsLiveCard => Recorder.IsRecording && !IsSearching
        && (listMode == ListMode.All || selectedDay == DateOnly.FromDateTime(DateTime.Now));

    public string LiveTitle => Recording.ChannelNameFor(Recorder.CurrentCall?.Label);

    public string LiveStatus => L.T("Recording · {0}", Recorder.ElapsedText);

    public string LiveFootnote => library.AI.Service == AIService.Off
        ? L.T("Audio only. Turn on transcripts in Settings › Transcription & AI.")
        : library.AI.AutoProcess && library.TranscribesNewCallsByItself
            ? L.T("Transcript, summary and tags are added automatically after you stop.")
            : L.T("Transcribe it from the call once you stop.");

    public string LiveHeadline => Recorder.AutoStarted ? L.T("Recording · started automatically") : L.T("Recording · started by hand");

    public string LiveHint => Recorder.AutoStarted
        ? L.T("{0} · stops by itself when the call ends", Recording.ChannelNameFor(Recorder.CurrentCall?.Label))
        : L.T("Press Stop or Ctrl+R when you're done");

    public IReadOnlyList<Recording> FilteredRecordings =>
        LibraryQueries.Filtered(library.Recordings, sourceFilter, tagFilter);

    public IReadOnlyList<Recording> ListedRecordings => listMode == ListMode.Day
        ? LibraryQueries.OnDay(FilteredRecordings, selectedDay)
        : FilteredRecordings;

    public void Select(DateOnly day)
    {
        listMode = ListMode.Day;
        selectedDay = day;
        calendarMonth = ArchiveCalendar.StartOfMonth(day);
        selection = ListedRecordings.FirstOrDefault()?.Id;
        Refresh();
    }

    public void SelectToday() => Select(DateOnly.FromDateTime(DateTime.Now));

    public void ShowAll()
    {
        listMode = ListMode.All;
        var filtered = FilteredRecordings;
        if (selection is null || !filtered.Any(recording => recording.Id == selection)) selection = filtered.FirstOrDefault()?.Id;
        Refresh();
    }

    public void ShowLatestDay() => Select(LibraryQueries.LatestDay(library.Recordings, DateTimeOffset.Now));

    public void ClearFilters()
    {
        sourceFilter.Clear();
        tagFilter.Clear();
        Refresh();
    }

    public void Toggle(FilterChipModel chip)
    {
        var filter = chip.IsTag ? tagFilter : sourceFilter;
        if (!filter.Remove(chip.Key)) filter.Add(chip.Key);
        Refresh();
    }

    public void ShowCallsTagged(string tag)
    {
        tagFilter.Clear();
        tagFilter.Add(tag);
        ShowAll();
    }

    public void ShiftMonth(int by)
    {
        calendarMonth = ArchiveCalendar.ShiftingMonth(calendarMonth, by);
        Refresh();
    }

    public void Focus(long id)
    {
        if (library.Recordings.FirstOrDefault(listed => listed.Id == id) is not { } recording) return;
        if (!LibraryQueries.PassesFilters(recording, sourceFilter, tagFilter))
        {
            sourceFilter.Clear();
            tagFilter.Clear();
        }
        var day = DayText.Day(recording.StartedAt);
        if (listMode == ListMode.Day) selectedDay = day;
        calendarMonth = ArchiveCalendar.StartOfMonth(day);
        selection = id;
        ShowingLive = false;
        Refresh();
    }

    public void Choose(CallRowModel row)
    {
        Selection = row.Id;
        ShowingLive = false;
        MarkSelection();
    }

    public void ShowLive()
    {
        ShowingLive = true;
        MarkSelection();
    }

    public void Move(int by)
    {
        var calls = Rows.OfType<CallRowModel>().ToList();
        if (calls.Count == 0) return;
        var index = calls.FindIndex(row => row.Id == selection);
        var target = index < 0 ? 0 : Math.Clamp(index + by, 0, calls.Count - 1);
        Choose(calls[target]);
    }

    public void Play(Recording recording) => shell.OpenFile(library.PathOf(recording));

    public void Reveal(Recording recording) => WindowsShell.Reveal(library.PathOf(recording));

    public void Transcribe(Recording recording, bool? summarizeAfter = null) => _ = library.TranscribeAsync(recording, summarizeAfter);

    public void Summarize(Recording recording) => _ = library.SummarizeAsync(recording);

    public void Submit(Recording recording) => _ = library.SubmitAsync(recording);

    public void CopyTranscript(Recording recording) =>
        Clipboard.SetText(library.TranscriptExport(recording).Render(TranscriptFormat.Text));

    public void ExportTranscript(Recording recording, TranscriptFormat format)
    {
        var export = library.TranscriptExport(recording);
        var dialog = new SaveFileDialog
        {
            FileName = export.SuggestedFileName(format),
            Filter = $"{format.Title()}|*.{format.FileExtension()}",
            AddExtension = true,
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, export.Render(format));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(error.Message, AppPaths.AppName, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public void AskToDelete(Recording recording)
    {
        var when = DateText.LongDateShortTime(recording.StartedAt);
        var answer = MessageBox.Show(
            L.T("The audio file from {0} moves to the Recycle Bin, where you can still get it back. Its transcript, summary and notes are deleted for good.", when),
            L.T("Delete “{0}”?", recording.Heading), MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);
        if (answer != MessageBoxResult.OK) return;
        if (selection == recording.Id) selection = LibraryQueries.NeighbourOf(recording, ListedRecordings)?.Id;
        WillTrash?.Invoke(recording);
        _ = library.TrashAsync(recording);
    }

    public void DeleteSelected()
    {
        if (ListedRecordings.FirstOrDefault(recording => recording.Id == selection) is { } recording) AskToDelete(recording);
    }

    private void RefreshSoon()
    {
        if (refreshPending) return;
        refreshPending = true;
        dispatcher.BeginInvoke(() =>
        {
            refreshPending = false;
            FollowNewest();
            Refresh();
        });
    }

    private void RecordingChanged()
    {
        if (Recorder.IsRecording)
        {
            ShowingLive = true;
        }
        else if (ShowingLive)
        {
            ShowingLive = false;
            followNewestUntil = DateTimeOffset.Now.AddSeconds(60);
        }
        ChangedAll(nameof(LiveHeadline), nameof(LiveHint), nameof(LiveFootnote), nameof(ShowsLiveView), nameof(ShowsDetail), nameof(ShowsNoSelection));
        Refresh();
    }

    private void FollowNewest()
    {
        var latest = library.Recordings.FirstOrDefault()?.Id;
        if (latest == newest) return;
        newest = latest;
        if (followNewestUntil is not { } until || latest is not { } id) return;
        followNewestUntil = null;
        if (DateTimeOffset.Now < until) Focus(id);
    }

    private void Refresh()
    {
        RebuildRows();
        RebuildCalendar();
        RebuildFilters();
        RebuildAccount();
        ShowSelection();
        ChangedAll(nameof(IsSearching), nameof(IsNotSearching), nameof(ShowsDay), nameof(ShowsAll), nameof(IsFiltering),
            nameof(HasSources), nameof(HasNoSources), nameof(HasTags), nameof(MonthName), nameof(MonthYear), nameof(ListTitle),
            nameof(ListSubtitle), nameof(ListIsEmpty), nameof(EmptyTitle), nameof(EmptyDetail), nameof(ShowsLiveCard),
            nameof(LiveFootnote), nameof(Selection), nameof(TrialPrompt));
    }

    private void RebuildRows()
    {
        var rows = new List<ListRow>();
        if (IsSearching)
        {
            foreach (var result in library.SearchResults(SearchText.Trim(), sourceFilter, tagFilter))
            {
                rows.Add(Row(result.Recording, result.Snippet, showsDate: true));
            }
        }
        else
        {
            DateOnly? lastDay = null;
            foreach (var recording in ListedRecordings)
            {
                var day = DayText.Day(recording.StartedAt);
                if (listMode == ListMode.All && day != lastDay)
                {
                    rows.Add(new DayHeaderRow(DayText.Title(day).ToUpper(CultureInfo.CurrentCulture)));
                    lastDay = day;
                }
                rows.Add(Row(recording, null, showsDate: false));
            }
        }
        Rows.Clear();
        foreach (var row in rows) Rows.Add(row);
        MarkSelection();

        var calls = rows.OfType<CallRowModel>().Select(row => row.Recording).ToList();
        var today = DateOnly.FromDateTime(DateTime.Now);
        ListTitle = IsSearching ? L.T("Results")
            : listMode == ListMode.Day ? DayText.Title(selectedDay)
            : IsFiltering ? L.T("Filtered calls") : L.T("All calls");
        if (calls.Count == 0)
        {
            ListSubtitle = listMode == ListMode.Day && selectedDay > today && !IsSearching ? L.T("Upcoming") : L.T("No calls");
        }
        else
        {
            var seconds = calls.Sum(recording => recording.Duration ?? 0);
            var parts = new List<string> { L.T("{0} calls", calls.Count), Recording.MinutesText(seconds) };
            if (IsFiltering) parts.Add(L.T("filtered"));
            ListSubtitle = string.Join(" · ", parts);
        }
        ListIsEmpty = calls.Count == 0 && !ShowsLiveCard;
        EmptyTitle = IsSearching ? L.T("Nothing found")
            : IsFiltering ? L.T("No calls match these filters")
            : listMode == ListMode.All ? L.T("No calls yet")
            : selectedDay > today ? L.T("This day hasn’t happened yet") : L.T("No calls on this day");
        EmptyDetail = IsSearching ? L.T("Try other words, or clear the filters.")
            : IsFiltering ? L.T("Clear the filters or pick another day.")
            : listMode == ListMode.All ? L.T("Calls you record show up here.")
            : L.T("Days with calls have a dot in the calendar.");
    }

    private CallRowModel Row(Recording recording, string? snippet, bool showsDate)
    {
        var time = DateText.ShortTime(recording.StartedAt);
        var when = (showsDate ? DayText.DayAndShortMonth(recording.StartedAt) + ", " + time : time) + " · " + recording.DurationShort;
        if (snippet is not null) return new CallRowModel(recording, when, snippet, "Normal", snippet);
        var (line, kind) = CallStates.Of(recording, library) switch
        {
            CallState.Processing => (L.T("Processing the recording…"), "Quiet"),
            CallState.Transcribing => (L.T("Transcribing… summary and tags will follow."), "Quiet"),
            CallState.Summarizing => (L.T("Summarizing…"), "Quiet"),
            CallState.Summarized => (recording.SummaryShort ?? "", "Normal"),
            CallState.Transcribed => (L.T("Transcript ready. No summary yet."), "Quiet"),
            CallState.Failed => (L.T("Transcription failed. Try again from the call."), "Error"),
            _ => (L.T("Not transcribed yet."), "Quiet"),
        };
        return new CallRowModel(recording, when, line, kind, null);
    }

    private void MarkSelection()
    {
        foreach (var row in Rows.OfType<CallRowModel>()) row.IsSelected = !ShowingLive && row.Id == selection;
        Changed(nameof(LiveIsSelected));
    }

    public bool LiveIsSelected => ShowingLive;

    private void RebuildCalendar()
    {
        var counts = ArchiveCalendar.Counts(FilteredRecordings);
        var today = DateOnly.FromDateTime(DateTime.Now);
        Days.Clear();
        foreach (var cell in ArchiveCalendar.Cells(calendarMonth))
        {
            var count = cell.InMonth ? counts.GetValueOrDefault(cell.Date) : 0;
            Days.Add(new DayCellModel(
                cell.Date, cell.Date.Day.ToString(CultureInfo.CurrentCulture), cell.InMonth,
                [.. Enumerable.Range(0, Math.Min(count, 3))], count > 0, cell.Date == today, cell.Date > today,
                cell.InMonth && listMode == ListMode.Day && cell.Date == selectedDay,
                cell.Date.ToString("d MMMM", CultureInfo.CurrentCulture) + ", " + ArchiveCalendar.CallsLabel(count)));
        }
    }

    private void RebuildFilters()
    {
        static int Rank(string key) => key == "Manual" ? 999 : Array.IndexOf(SourceOrder, key) is >= 0 and var index ? index : 100;
        var sources = library.Recordings.GroupBy(recording => recording.SourceKey)
            .OrderBy(group => Rank(group.Key)).ThenBy(group => group.Key, StringComparer.Ordinal);
        SourceChips.Clear();
        foreach (var source in sources)
        {
            SourceChips.Add(new FilterChipModel(source.Key, Recording.SourceTitle(source.Key),
                source.Count().ToString(CultureInfo.CurrentCulture), sourceFilter.Contains(source.Key), IsTag: false));
        }
        TagChips.Clear();
        foreach (var tag in library.AllTags.Take(24))
        {
            TagChips.Add(new FilterChipModel(tag, tag, "", tagFilter.Contains(tag), IsTag: true));
        }
    }

    private void ShowSelection()
    {
        var recording = selection is { } id ? library.Recordings.FirstOrDefault(listed => listed.Id == id) : null;
        if (recording is null)
        {
            Detail = null;
        }
        else if (Detail is { } shown && shown.Id == recording.Id)
        {
            shown.Update(recording);
        }
        else
        {
            Detail = new CallDetailViewModel(this, recording, dispatcher);
        }
        MarkSelection();
    }
}
