using System.Net;
using System.Text;
using System.Text.Json;

namespace DoggoDex.Web.Tests.Testing;

/// <summary>
/// An <see cref="HttpMessageHandler"/> that answers whatever a test says and records what was sent, so the HTTP
/// clients can be tested for the thing they actually do: turn status codes and problem bodies into the outcome
/// a page renders.
/// </summary>
internal sealed class StubHttp : HttpMessageHandler
{
    private readonly HttpResponseMessage _answer;

    private bool _captured;
    private string? _body;
    private string? _mediaType;

    public StubHttp(HttpResponseMessage response) => _answer = response;

    /// <summary>Every request that reached the client, in order.</summary>
    public List<(HttpMethod Method, Uri? Uri, string? Body)> Requests { get; } = [];

    /// <summary>A client that always answers <paramref name="response"/>, exposing what it was sent.</summary>
    public static HttpClient Client(HttpResponseMessage response, out StubHttp stub)
    {
        stub = new StubHttp(response);

        return new HttpClient(stub) { BaseAddress = new Uri("http://api.test/") };
    }

    /// <summary>A client that always answers <paramref name="response"/>.</summary>
    public static HttpClient Client(HttpResponseMessage response) => Client(response, out _);

    /// <summary>A JSON answer with <paramref name="status"/> and the given body.</summary>
    public static HttpResponseMessage Json(HttpStatusCode status, object? body = null)
    {
        var response = new HttpResponseMessage(status);

        if (body is not null)
        {
            response.Content = new StringContent(
                JsonSerializer.Serialize(body, body.GetType(), new JsonSerializerOptions(JsonSerializerDefaults.Web)),
                Encoding.UTF8,
                "application/json");
        }

        return response;
    }

    /// <summary>The API's <c>ProblemDetails</c>: a title, and usually a detail.</summary>
    public static HttpResponseMessage Problem(HttpStatusCode status, string title, string? detail = null) =>
        Json(status, detail is null ? new { title } : new { title, detail });

    /// <summary>The model binder's <c>ValidationProblemDetails</c>: per-field messages.</summary>
    public static HttpResponseMessage Validation(string title, Dictionary<string, string[]> errors) =>
        Json(HttpStatusCode.BadRequest, new { title, errors });

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var body = request.Content is null
            ? null
            : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        Requests.Add((request.Method, request.RequestUri, body));

        return await AnswerAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// A fresh response per request, because the caller disposes what it is given: a client that sends twice — the
    /// upload and then the delete, say — would otherwise be handed the same, already-disposed, response.
    /// </summary>
    private async Task<HttpResponseMessage> AnswerAsync(CancellationToken cancellationToken)
    {
        if (!_captured)
        {
            _captured = true;
            _body = _answer.Content is null
                ? null
                : await _answer.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            _mediaType = _answer.Content?.Headers.ContentType?.MediaType;
        }

        var response = new HttpResponseMessage(_answer.StatusCode);

        if (_body is not null)
        {
            response.Content = new StringContent(_body, Encoding.UTF8, _mediaType ?? "application/json");
        }

        return response;
    }
}
