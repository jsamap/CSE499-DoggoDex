using System.Net.Http.Headers;
using DoggoDex.Shared.Auth;
using DoggoDex.Shared.Models;
using DoggoDex.Web.Api;

namespace DoggoDex.Web.Tests.Testing;

/// <summary>
/// An <see cref="IAuthApi"/> that answers whatever a test tells it to, and remembers what it was asked. The
/// real client is a thin HTTP wrapper, so replacing it keeps what these tests are about — the cookie this app
/// writes and the redirect it makes — without needing a second web server.
/// </summary>
internal sealed class FakeAuthApi : IAuthApi
{
    public List<LoginRequest> Logins { get; } = [];

    public List<RegisterRequest> Registrations { get; } = [];

    public AuthOutcome LoginResult { get; set; } = new(AuthStatus.InvalidCredentials);

    public AuthOutcome RegisterResult { get; set; } = new(AuthStatus.InvalidCredentials);

    public Task<AuthOutcome> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        Logins.Add(request);

        return Task.FromResult(LoginResult);
    }

    public Task<AuthOutcome> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        Registrations.Add(request);

        return Task.FromResult(RegisterResult);
    }

    /// <summary>
    /// A successful answer carrying a token that expires at <paramref name="expiresAtUtc"/>. The token's
    /// <c>sub</c> and <see cref="UserInfo.Id"/> are the same id, as the API's own login makes them, so a page that
    /// recognises "its own" rows can be tested against an account whose id the test chose.
    /// </summary>
    public static AuthOutcome SignedIn(
        DateTimeOffset expiresAtUtc,
        UserRole role = UserRole.Owner,
        string email = "owner@example.test",
        Guid? userId = null)
    {
        var id = userId ?? Guid.NewGuid();

        return new(AuthStatus.SignedIn, new AuthResponse
        {
            Token = TestJwt.WithExpiry(expiresAtUtc, id, role.ToString(), email),
            ExpiresAtUtc = expiresAtUtc.UtcDateTime,
            User = new UserInfo { Id = id, Email = email, Role = role }
        });
    }
}

/// <summary>
/// Posts the forms the way a browser does: fetch the page, keep the antiforgery token (and its cookie), then
/// submit the fields plus the handler name the framework generated for the form.
/// </summary>
internal static class BrowserForms
{
    /// <summary>Submits a component's <c>EditForm</c>, whose handler name the framework puts in the page.</summary>
    public static async Task<HttpResponseMessage> SubmitAsync(
        HttpClient browser,
        string pageUrl,
        string formName,
        IReadOnlyDictionary<string, string> fields)
    {
        var html = await browser.GetStringAsync(pageUrl).ConfigureAwait(false);

        var form = new Dictionary<string, string>(fields)
        {
            ["_handler"] = AntiforgeryField.HandlerFrom(html, formName),
            [AntiforgeryField.Name] = AntiforgeryField.From(html)
        };

        return await browser.PostAsync(pageUrl, new FormUrlEncodedContent(form)).ConfigureAwait(false);
    }

    /// <summary>
    /// Submits a form that carries a file, the way a browser does: the fields and the hidden inputs travel as
    /// <c>multipart/form-data</c> parts, alongside one part named after the input. A form that is not
    /// <c>enctype="multipart/form-data"</c> would lose the file entirely, which is exactly what a test that only
    /// checked for the input's presence would miss.
    /// </summary>
    /// <param name="fileBytes">The content of the uploaded file. Empty means an untouched file input.</param>
    public static async Task<HttpResponseMessage> SubmitWithFileAsync(
        HttpClient browser,
        string pageUrl,
        string formName,
        IReadOnlyDictionary<string, string> fields,
        string inputName,
        byte[] fileBytes,
        string fileName = "photo.png",
        string contentType = "image/png")
    {
        var html = await browser.GetStringAsync(pageUrl).ConfigureAwait(false);

        using var content = new MultipartFormDataContent
        {
            { new StringContent(AntiforgeryField.HandlerFrom(html, formName)), "_handler" },
            { new StringContent(AntiforgeryField.From(html)), AntiforgeryField.Name }
        };

        foreach (var (field, value) in fields)
        {
            content.Add(new StringContent(value), field);
        }

        var file = new ByteArrayContent(fileBytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        content.Add(file, inputName, fileName);

        return await browser.PostAsync(pageUrl, content).ConfigureAwait(false);
    }

    /// <summary>
    /// The antiforgery token and cookie a page hands out. Fetched from a real page with the same client, so the
    /// token and the antiforgery cookie match — which is what makes the sign-out test meaningful.
    /// </summary>
    public static async Task<string> AntiforgeryTokenAsync(HttpClient browser, string pageUrl)
    {
        var html = await browser.GetStringAsync(pageUrl).ConfigureAwait(false);

        return AntiforgeryField.From(html);
    }

    /// <summary>A plain form post with no handler: what the sign-out form at the nav sends to the endpoint.</summary>
    public static Task<HttpResponseMessage> PostEndpointAsync(
        HttpClient browser,
        string endpointUrl,
        IReadOnlyDictionary<string, string> fields) =>
        browser.PostAsync(endpointUrl, new FormUrlEncodedContent(fields));
}
