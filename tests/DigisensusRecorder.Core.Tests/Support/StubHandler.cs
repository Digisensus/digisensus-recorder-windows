using System.Net;
using System.Text;
using System.Text.Json;

namespace DigisensusRecorder.Core.Tests;

internal sealed record SentRequest(Uri Url, HttpMethod Method, byte[] Body, IReadOnlyDictionary<string, string> Headers)
{
    public string? Header(string name) => Headers.GetValueOrDefault(name);

    public JsonElement? Json => JsonRead.Object(Body);
}

internal sealed record Answer(int Status, string Body, IReadOnlyDictionary<string, string>? Headers = null);

internal sealed class StubHandler : HttpMessageHandler
{
    private readonly Lock gate = new();
    private readonly Queue<Answer> answers = new();
    private readonly List<SentRequest> requests = [];
    private Answer? standing;
    private Func<SentRequest, Answer?>? router;

    public IReadOnlyList<SentRequest> Requests
    {
        get
        {
            lock (gate) return [.. requests];
        }
    }

    public IReadOnlyList<JsonElement> SentBodies => [.. Requests.Select(request => request.Json).OfType<JsonElement>()];

    public void Enqueue(int status, string body, IReadOnlyDictionary<string, string>? headers = null)
    {
        lock (gate) answers.Enqueue(new Answer(status, body, headers));
    }

    public void AlwaysAnswer(int status, string body, IReadOnlyDictionary<string, string>? headers = null)
    {
        lock (gate) standing = new Answer(status, body, headers);
    }

    public void Route(Func<SentRequest, Answer?> route)
    {
        lock (gate) router = route;
    }

    public void Forget()
    {
        lock (gate)
        {
            requests.Clear();
            answers.Clear();
        }
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var header in request.Headers) headers[header.Key] = string.Join(", ", header.Value);
        if (request.Content is not null)
        {
            foreach (var header in request.Content.Headers) headers[header.Key] = string.Join(", ", header.Value);
        }
        var sent = new SentRequest(request.RequestUri!, request.Method, body, headers);
        Answer answer;
        lock (gate)
        {
            requests.Add(sent);
            answer = router?.Invoke(sent) ?? (answers.Count > 0 ? answers.Dequeue() : standing ?? new Answer(500, ""));
        }
        var response = new HttpResponseMessage((HttpStatusCode)answer.Status)
        {
            Content = new ByteArrayContent(Encoding.UTF8.GetBytes(answer.Body)),
            RequestMessage = request,
        };
        foreach (var (name, value) in answer.Headers ?? new Dictionary<string, string>())
        {
            response.Headers.TryAddWithoutValidation(name, value);
        }
        return response;
    }
}
