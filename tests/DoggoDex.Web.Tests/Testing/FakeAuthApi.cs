using System.Collections.Concurrent;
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

    /// <summary>Every refresh token presented to <see cref="RefreshAsync"/>, in order. Safe to read while requests run.</summary>
    public ConcurrentQueue<string> Refreshes { get; } = new();

    /// <summary>Every refresh token presented to <see cref="LogoutAsync"/>, in order. Safe to read while requests run.</summary>
    public ConcurrentQueue<string> Logouts { get; } = new();

    public AuthOutcome LoginResult { get; set; } = new(AuthStatus.InvalidCredentials);

    public AuthOutcome RegisterResult { get; set; } = new(AuthStatus.InvalidCredentials);

    /// <summary>What a refresh answers. Defaults to a dead session, because that is the interesting case to get wrong.</summary>
    public AuthOutcome RefreshResult { get; set; } = new(AuthStatus.SessionExpired);

    /// <summary>What the API says to a sign-out. False models an API that is down; the browser signs out anyway.</summary>
    public bool LogoutSucceeds { get; set; } = true;

    /// <summary>
    /// Runs instead of <see cref="RefreshResult"/> when set. A test uses it to hold the call open and prove that
    /// concurrent requests share one refresh rather than racing each other.
    /// </summary>
    public Func<string, Task<AuthOutcome>>? OnRefresh { get; set; }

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

    public Task<AuthOutcome> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        Refreshes.Enqueue(refreshToken);

        return OnRefresh is { } handler ? handler(refreshToken) : Task.FromResult(RefreshResult);
    }

    public Task<bool> LogoutAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        Logouts.Enqueue(refreshToken);

        return Task.FromResult(LogoutSucceeds);
    }

    /// <summary>
    /// A successful answer carrying a token that expires at <paramref name="expiresAtUtc"/>. The token's
    /// <c>sub</c> and <see cref="UserInfo.Id"/> are the same id, as the API's own login makes them, so a page that
    /// recognises "its own" rows can be tested against an account whose id the test chose.
    /// </summary>
    /// <param name="refreshToken">
    /// The refresh token to hand back. Defaulted to a fixed, obviously fake value: these tests are about what the
    /// cookie does with it, and a random one would make a failure impossible to read.
    /// </param>
    /// <param name="refreshExpiresAtUtc">
    /// When that token stops being accepted — the instant the browser cookie now expires at (DOG-9). Absolute rather
    /// than a duration so a test can assert the cookie against an exact value.
    /// </param>
    public static AuthOutcome SignedIn(
        DateTimeOffset expiresAtUtc,
        UserRole role = UserRole.Owner,
        string email = "owner@example.test",
        Guid? userId = null,
        string refreshToken = "refresh-token-from-the-fake-api",
        DateTimeOffset? refreshExpiresAtUtc = null)
    {
        var id = userId ?? Guid.NewGuid();

        return new(AuthStatus.SignedIn, new AuthResponse
        {
            Token = TestJwt.WithExpiry(expiresAtUtc, id, role.ToString(), email),
            ExpiresAtUtc = expiresAtUtc.UtcDateTime,
            RefreshToken = refreshToken,
            RefreshExpiresAtUtc = (refreshExpiresAtUtc ?? DateTimeOffset.UtcNow.AddDays(7)).UtcDateTime,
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
