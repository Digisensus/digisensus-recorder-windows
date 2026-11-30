using System.Windows.Threading;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public sealed class AgentAccess : Observable
{
    public const int ShownActivity = 15;

    private static readonly byte[] ShuttingDown = "{\"ok\":false,\"error\":\"shutting down\"}"u8.ToArray();

    private readonly AgentSettings settings;
    private readonly AgentCommands commands;
    private readonly IAppLog log;
    private readonly Dispatcher dispatcher;
    private AgentSocketServer? server;
    private bool isListening;
    private string? serverFailure;

    public AgentAccess(RecorderModel model, ISettingsStore settings, IAppLog log, Dispatcher dispatcher)
    {
        this.settings = new AgentSettings(settings);
        this.log = log;
        this.dispatcher = dispatcher;
        commands = new AgentCommands(model, new AgentLibrary(model.Library), this.settings, log);
        commands.ActivityChanged += () => dispatcher.BeginInvoke(ShowActivity);
        UpdateServer();
    }

    public static string HelperPath { get; } = Path.Combine(AppContext.BaseDirectory, "recorder.exe");

    public static string SocketName => AgentSocket.Name;

    public bool IsEnabled
    {
        get => settings.IsEnabled;
        set
        {
            if (settings.IsEnabled == value) return;
            settings.IsEnabled = value;
            Changed();
            UpdateServer();
        }
    }

    public bool CanReadArchive
    {
        get => settings.CanReadArchive;
        set
        {
            if (settings.CanReadArchive == value) return;
            settings.CanReadArchive = value;
            Changed();
        }
    }

    public bool CanControlRecording
    {
        get => settings.CanControlRecording;
        set
        {
            if (settings.CanControlRecording == value) return;
            settings.CanControlRecording = value;
            Changed();
        }
    }

    public bool IsListening
    {
        get => isListening;
        private set => Set(ref isListening, value);
    }

    public string? ServerFailure
    {
        get => serverFailure;
        private set => Set(ref serverFailure, value);
    }

    public IReadOnlyList<AgentActivity> Activity => commands.Activity;

    public IReadOnlyList<AgentActivity> RecentActivity => [.. Activity.Take(ShownActivity)];

    public bool HasActivity => Activity.Count > 0;

    public string ActivityTitle => L.T("Recent agent activity ({0})", Activity.Count);

    public void ClearActivity() => commands.ClearActivity();

    public void ShutDown() => server?.Stop();

    private void ShowActivity() =>
        ChangedAll(nameof(Activity), nameof(RecentActivity), nameof(HasActivity), nameof(ActivityTitle));

    private void UpdateServer()
    {
        ServerFailure = null;
        if (IsEnabled && server is null)
        {
            var opened = new AgentSocketServer(SocketName, Respond);
            try
            {
                opened.Start();
                server = opened;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                ServerFailure = L.T("Couldn't open the agent socket: {0}", error.Message);
                log.Write($"agent socket failed: {Core.Log.Describe(error)}");
            }
        }
        else if (!IsEnabled && server is not null)
        {
            server.Stop();
            server = null;
        }
        IsListening = server?.IsListening ?? false;
    }

    private async Task<byte[]> Respond(byte[] request)
    {
        try
        {
            return await await dispatcher.InvokeAsync(() => commands.RespondAsync(request));
        }
        catch (OperationCanceledException)
        {
            return ShuttingDown;
        }
    }
}
