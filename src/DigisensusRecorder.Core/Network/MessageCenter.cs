using System.Globalization;
using System.Text.Json;

namespace DigisensusRecorder.Core;

public sealed record BroadcastMessage(long Id, string Title, string Summary, string Html, DateTimeOffset PublishedAt, DateTimeOffset UpdatedAt);

public sealed class MessageCenter
{
    public const string MessageIDKey = "messageID";

    private const string CacheKey = "messagesCache";
    private const string NotifiedThroughKey = "messagesNotifiedThrough";
    private const string ReadKey = "messagesRead";
    private const int AnnounceMax = 3;

    private static readonly TimeSpan AnnounceWithin = TimeSpan.FromDays(7);

    private readonly AppHttp http;
    private readonly UsageStatistics statistics;
    private readonly ISettingsStore settings;
    private readonly Uri server;
    private readonly IAppLog log;
    private readonly TimeProvider time;
    private readonly Lock gate = new();

    private IReadOnlyList<BroadcastMessage> messages = [];
    private HashSet<long> read = [];
    private long? selected;
    private string? etag;
    private bool polling;
    private bool launchReported;

    public MessageCenter(
        AppHttp http, UsageStatistics statistics, ISettingsStore settings, Uri? server = null, IAppLog? log = null, TimeProvider? time = null)
    {
        this.http = http;
        this.statistics = statistics;
        this.settings = settings;
        this.server = server ?? DigisensusAccount.DefaultServer;
        this.log = log ?? NoLog.Instance;
        this.time = time ?? TimeProvider.System;
        if (settings.GetString(CacheKey) is { } cached && JsonRead.Object(cached) is { } cache)
        {
            try
            {
                messages = Decoded(cache);
                etag = cache.Str("etag");
            }
            catch (FormatException)
            {
            }
        }
        read = [.. settings.GetIntegers(ReadKey) ?? []];
    }

    public static TimeSpan Interval { get; } =
        Environment.GetEnvironmentVariable("DSREC_MESSAGES_POLL") is { } value && Strings.Number(value) is >= 5 and var seconds
            ? TimeSpan.FromSeconds(seconds)
            : TimeSpan.FromMinutes(15);

    public event Action? Changed;

    public event Action<IReadOnlyList<BroadcastMessage>>? Announced;

    public event Action<IReadOnlyList<long>>? Withdrawn;

    public IReadOnlyList<BroadcastMessage> Messages => Locked(() => messages);

    public IReadOnlySet<long> Read => Locked(() => new HashSet<long>(read));

    public long? Selected
    {
        get => Locked(() => selected);
        set
        {
            lock (gate) selected = value;
            Changed?.Invoke();
        }
    }

    public int UnreadCount => Locked(() => messages.Count(message => !read.Contains(message.Id)));

    public static string NotificationID(long id) => string.Create(CultureInfo.InvariantCulture, $"message-{id}");

    public async Task RunAsync(CancellationToken cancellation)
    {
        try
        {
            while (true)
            {
                await PollAsync(cancellation);
                await Task.Delay(Interval, time, cancellation);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    public async Task PollAsync(CancellationToken cancellation = default)
    {
        lock (gate)
        {
            if (polling) return;
            polling = true;
        }
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(server.AbsoluteUri.TrimEnd('/') + "/v1/messages"));
            if (Locked(() => etag) is { } known) request.SetHeader("If-None-Match", known);
            statistics.Tag(request, launch: !Locked(() => launchReported));
            var reply = await http.SendAsync(request, TimeSpan.FromSeconds(20), cancellation);
            lock (gate) launchReported = true;
            switch (reply.Status)
            {
                case 200:
                    var answer = JsonRead.Object(reply.Body) ?? throw new FormatException("The data couldn't be read because it isn't in the correct format.");
                    Update(Decoded(answer), reply.Header("ETag"));
                    break;
                case 304:
                    break;
                default:
                    log.Write(string.Create(CultureInfo.InvariantCulture, $"messages: server answered {reply.Status}"));
                    break;
            }
        }
        catch (Exception error) when (error is HttpRequestException or FormatException)
        {
            log.Write($"messages: {error.Message}");
        }
        finally
        {
            lock (gate) polling = false;
        }
    }

    public void MarkRead(long? id)
    {
        lock (gate)
        {
            if (id is not { } marked || !messages.Any(message => message.Id == marked) || !read.Add(marked)) return;
            SaveRead();
        }
        Withdrawn?.Invoke([id.Value]);
        Changed?.Invoke();
    }

    public void ShowSample(BroadcastMessage message)
    {
        lock (gate)
        {
            messages = [message];
            selected = message.Id;
        }
        Changed?.Invoke();
    }

    private void Update(IReadOnlyList<BroadcastMessage> list, string? newTag)
    {
        List<long> gone;
        List<BroadcastMessage> announce = [];
        lock (gate)
        {
            gone = [.. messages.Select(message => message.Id).Except(list.Select(message => message.Id))];
            messages = list;
            etag = newTag;
            settings.Set(CacheKey, Encoded(newTag, list));
            if (gone.Count > 0 && selected is { } shown && gone.Contains(shown)) selected = null;
            read.IntersectWith(list.Select(message => message.Id));
            SaveRead();

            var notifiedThrough = settings.GetInteger(NotifiedThroughKey) ?? 0;
            var fresh = list.Where(message => message.Id > notifiedThrough).ToList();
            if (fresh.Count > 0)
            {
                settings.Set(NotifiedThroughKey, fresh.Max(message => message.Id));
                var now = time.GetUtcNow();
                announce = [.. fresh.Where(message => now - message.PublishedAt < AnnounceWithin)
                    .OrderByDescending(message => message.Id).Take(AnnounceMax)];
            }
        }
        if (gone.Count > 0) Withdrawn?.Invoke(gone);
        Changed?.Invoke();
        if (announce.Count > 0) Announced?.Invoke(announce);
    }

    private void SaveRead() => settings.Set(ReadKey, read.Order());

    private static IReadOnlyList<BroadcastMessage> Decoded(JsonElement answer)
    {
        if (answer.Member("messages") is not { } listed) return [];
        var items = JsonRead.AsObjects(listed) ?? throw Unreadable("messages");
        return [.. items.Select(item => new BroadcastMessage(
            item.Int("id") ?? throw Unreadable("id"),
            item.Str("title") ?? throw Unreadable("title"),
            item.Str("summary") ?? throw Unreadable("summary"),
            item.Str("html") ?? throw Unreadable("html"),
            Date(item, "published_at"),
            Date(item, "updated_at")))];
    }

    private static DateTimeOffset Date(JsonElement item, string key)
    {
        var text = item.Str(key) ?? throw Unreadable(key);
        return DateText.ParseInternet(text) ?? throw new FormatException($"not a date: {text}");
    }

    private static FormatException Unreadable(string key) => new($"The data couldn't be read because \"{key}\" is missing or isn't in the correct format.");

    private static string Encoded(string? tag, IReadOnlyList<BroadcastMessage> list) => JsonText.Compact(JsonText.WithoutNulls(
        ("etag", tag),
        ("messages", list.Select(message => new Dictionary<string, object?>
        {
            ["id"] = message.Id,
            ["title"] = message.Title,
            ["summary"] = message.Summary,
            ["html"] = message.Html,
            ["published_at"] = DateText.InternetUTC(message.PublishedAt),
            ["updated_at"] = DateText.InternetUTC(message.UpdatedAt),
        }).ToList())));

    private T Locked<T>(Func<T> get)
    {
        lock (gate) return get();
    }
}
