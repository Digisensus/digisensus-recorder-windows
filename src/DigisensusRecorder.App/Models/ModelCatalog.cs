using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public sealed class ModelCatalog : Observable
{
    public enum State
    {
        Loading,
        Listed,
        NeedsKey,
        Unlisted,
    }

    private static readonly TimeSpan TypingPause = TimeSpan.FromMilliseconds(500);

    private State current = State.Loading;
    private IReadOnlyList<string> offered = [];
    private string loadedFrom = "";

    public State Current => current;

    public IReadOnlyList<string> Offered => offered;

    public int Reloads { get; private set; }

    public string? Hint => current switch
    {
        State.Loading => L.T("Loading the server's models…"),
        State.NeedsKey => L.T("Enter the API key to load the model list."),
        State.Unlisted => L.T("This server doesn't list its models. Type the name."),
        _ => null,
    };

    public void Reload() => Reloads += 1;

    public async Task<bool> LoadAsync(
        IAIServiceSettings settings, AIPurpose purpose, AppHttp http, AppVersion appVersion, CancellationToken cancellation)
    {
        if (loadedFrom != settings.Server) Show(State.Loading, []);
        ListedModels answer;
        try
        {
            await Task.Delay(TypingPause, cancellation);
            answer = await ModelList.FetchAsync(settings, purpose, http, appVersion, cancellation);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        if (cancellation.IsCancellationRequested) return false;
        loadedFrom = settings.Server;
        if (answer.Status == 200 && answer.Names.Count > 0) Show(State.Listed, ModelList.Offered(answer.Names, purpose));
        else Show(answer.Status is 401 or 403 ? State.NeedsKey : State.Unlisted, []);
        return true;
    }

    private void Show(State state, IReadOnlyList<string> names)
    {
        current = state;
        offered = names;
        Changed(nameof(Current));
    }
}
