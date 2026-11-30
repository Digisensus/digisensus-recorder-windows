using System.Windows.Threading;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public sealed class OwnServiceViewModel : Observable, IDisposable
{
    private readonly LibraryStore library;
    private readonly AppHttp http;
    private readonly AppVersion appVersion;
    private readonly Dispatcher dispatcher;
    private readonly AIPurpose purpose;
    private readonly ModelCatalog catalog = new();
    private IReadOnlyList<PopUpEntry> modelEntries = [];
    private string? committedServer;
    private string? listedFrom;
    private CancellationTokenSource? loading;
    private bool isActive;

    public OwnServiceViewModel(LibraryStore library, AIPurpose purpose, AppHttp http, AppVersion appVersion, Dispatcher dispatcher)
    {
        this.library = library;
        this.purpose = purpose;
        this.http = http;
        this.appVersion = appVersion;
        this.dispatcher = dispatcher;
        Services = ServicePicker.Entries([purpose]);
        committedServer = Settings.Server;
        modelEntries = OfferedModels();
        library.AI.Changed += RefreshLater;
        library.Changed += RefreshLater;
        catalog.PropertyChanged += (_, _) => Refresh();
    }

    public string Header => purpose == AIPurpose.Transcription ? L.T("Transcription (speech-to-text)") : L.T("Summaries (LLM)");

    public IReadOnlyList<PopUpEntry> Services { get; }

    public string? PresetId
    {
        get => Preset.Id;
        set
        {
            if (AIPreset.Named(value) is not { } preset || preset.Id == Preset.Id) return;
            library.Choose(preset, purpose);
            CommitServer();
            Refresh();
        }
    }

    public bool HasFixedServer => Preset.Server is not null;

    public string FixedServer => Preset.Server ?? "";

    public string Server
    {
        get => Settings.Server;
        set
        {
            if (value is not null && value != Settings.Server) Update(server: value);
        }
    }

    public string AddressPrompt => Preset.AddressPrompt(purpose);

    public string ServerHint =>
        L.T("Include the version path the server documents, usually /v1, as in {0}. An address without a path gets /v1 added.", AddressPrompt);

    public string ApiKey
    {
        get => Settings.ApiKey;
        set
        {
            if (value is not null && value != Settings.ApiKey) Update(apiKey: value);
        }
    }

    public string KeyPrompt => Preset.KeyPrompt;

    public string ModelLabel => purpose == AIPurpose.Transcription ? L.T("ASR model") : L.T("LLM model");

    public string? ModelHint => catalog.Hint;

    public bool IsUnlisted => catalog.Current == ModelCatalog.State.Unlisted;

    public string ModelPrompt => Preset.SuggestedModel(purpose) ?? L.T("Model name");

    public IReadOnlyList<PopUpEntry> ModelEntries => modelEntries;

    public string Model
    {
        get => Settings.Model;
        set
        {
            if (value is not null && value != Settings.Model) Update(model: value);
        }
    }

    public string Status => (purpose == AIPurpose.Transcription ? library.ConnectionStatus : library.SummaryConnectionStatus) ?? "";

    public bool IsActive
    {
        get => isActive;
        set
        {
            if (isActive == value) return;
            isActive = value;
            if (value)
            {
                LoadModelsIfChanged();
            }
            else
            {
                loading?.Cancel();
                listedFrom = null;
            }
        }
    }

    public void TestConnection()
    {
        CommitServer();
        catalog.Reload();
        LoadModelsIfChanged();
        _ = purpose == AIPurpose.Transcription ? library.CheckConnectionAsync() : library.CheckSummaryConnectionAsync();
    }

    public void CommitServer()
    {
        var address = ServerAddress.WithoutCredentials(Settings.Server);
        if (address != Settings.Server) Update(server: address);
        committedServer = address;
        LoadModelsIfChanged();
    }

    public void Dispose()
    {
        library.AI.Changed -= RefreshLater;
        library.Changed -= RefreshLater;
        loading?.Cancel();
    }

    private IAIServiceSettings Settings => purpose == AIPurpose.Transcription ? library.AI.Transcription : library.AI.Summary;

    private AIPreset Preset => Settings.ServicePreset(purpose);

    private string ListedServer => Preset.Server is null ? committedServer ?? Settings.Server : Settings.Server;

    private void Update(string? server = null, string? apiKey = null, string? model = null)
    {
        if (purpose == AIPurpose.Transcription)
        {
            var saved = library.AI.Transcription;
            library.AI.Transcription = saved with
            {
                Server = server ?? saved.Server, ApiKey = apiKey ?? saved.ApiKey, Model = model ?? saved.Model,
            };
        }
        else
        {
            var saved = library.AI.Summary;
            library.AI.Summary = saved with
            {
                Server = server ?? saved.Server, ApiKey = apiKey ?? saved.ApiKey, Model = model ?? saved.Model,
            };
        }
    }

    private void RefreshLater() => dispatcher.BeginInvoke(Refresh);

    private void Refresh()
    {
        var offered = OfferedModels();
        if (!offered.SequenceEqual(modelEntries))
        {
            modelEntries = offered;
            Changed(nameof(ModelEntries));
        }
        Changed("");
        LoadModelsIfChanged();
    }

    private IReadOnlyList<PopUpEntry> OfferedModels()
    {
        var model = Settings.Model;
        IReadOnlyList<string> offered = catalog.Current == ModelCatalog.State.Listed
            ? catalog.Offered
            : [.. new[] { model, Preset.SuggestedModel(purpose) ?? "" }.Where(name => name.Length > 0).Distinct()];
        var entries = offered.Select(name => PopUpEntry.Item(name, name)).ToList();
        if (model.Length == 0) entries.Insert(0, PopUpEntry.Item("", L.T("Choose a model")));
        else if (!offered.Contains(model)) entries.Insert(0, PopUpEntry.Item(model, L.T("{0} (not offered)", model)));
        return entries;
    }

    private void LoadModelsIfChanged()
    {
        if (!isActive) return;
        var server = ListedServer;
        var wanted = $"{server}\n{Settings.ApiKey}\n{catalog.Reloads}";
        if (wanted == listedFrom) return;
        listedFrom = wanted;
        loading?.Cancel();
        loading = new CancellationTokenSource();
        _ = LoadModelsAsync(server, loading.Token);
    }

    private async Task LoadModelsAsync(string server, CancellationToken cancellation)
    {
        IAIServiceSettings listed = purpose == AIPurpose.Transcription
            ? library.AI.Transcription with { Server = server }
            : library.AI.Summary with { Server = server };
        if (!await catalog.LoadAsync(listed, purpose, http, appVersion, cancellation)) return;
        if (catalog.Current != ModelCatalog.State.Listed || catalog.Offered.Contains(Settings.Model)) return;
        if (Preset.SuggestedModel(purpose) is { } suggested && catalog.Offered.Contains(suggested)) Update(model: suggested);
    }
}
