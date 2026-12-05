using System.Collections.Concurrent;
using System.Net;
using DoggoDex.Shared.Auth;
using DoggoDex.Shared.Models;
using DoggoDex.Web.Api;
using DoggoDex.Web.Auth;
using DoggoDex.Web.Tests.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DoggoDex.Web.Tests.Auth;

/// <summary>
/// The renewal middleware (DOG-9): a session whose access token has expired — or is about to — is renewed before the
/// page renders, and a session the API will not renew is ended with the same message an API 401 produces.
/// </summary>
/// <remarks>
/// The API is a fake, so what these pin is the web app's own decision: when it renews, what it writes back, and what
/// a visitor sees when renewal fails. No token is ever asserted to be present in a page or a log; the tests assert
/// the opposite.
/// </remarks>
public class TokenRefreshTests
{
    private const string RefreshToken = "refresh-token-1";
    private const string RenewedRefreshToken = "refresh-token-2";

    [Fact]
    public async Task AnExpiredAccessToken_IsRenewed_AndWrittenBackIntoTheCookie()
    {
        var api = new FakeAuthApi();
        using var app = new WebApp(services => services.AddSingleton<IAuthApi>(api));
        using var browser = await SignInAsync(app, api, DateTimeOffset.UtcNow.AddMinutes(-5));

        var renewed = FakeAuthApi.SignedIn(
            DateTimeOffset.UtcNow.AddMinutes(15),
            refreshToken: RenewedRefreshToken);
        api.RefreshResult = renewed;

        using var response = await browser.GetAsync("/search");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(RefreshToken, Assert.Single(api.Refreshes));

        // A new ticket replaces the old one in the same response that served the page.
        Assert.Contains(
            response.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [],
            cookie => cookie.StartsWith($"{AuthCookie.Scheme}=", StringComparison.Ordinal)
                && !cookie.StartsWith($"{AuthCookie.Scheme}=;", StringComparison.Ordinal));

        // And the browser now holds the renewed session: signing out sends the *new* refresh token to the API.
        var page = await browser.GetStringAsync("/search");
        Assert.Contains("Sign out", page, StringComparison.Ordinal);

        var token = await BrowserForms.AntiforgeryTokenAsync(browser, "/search");
        await BrowserForms.PostEndpointAsync(
            browser,
            "/logout",
            new Dictionary<string, string> { [AntiforgeryField.Name] = token });

        Assert.Equal(RenewedRefreshToken, Assert.Single(api.Logouts));
    }

    [Fact]
    public async Task ATokenWithinAMinuteOfExpiry_IsRenewedToo()
    {
        var api = new FakeAuthApi();
        using var app = new WebApp(services => services.AddSingleton<IAuthApi>(api));
        using var browser = await SignInAsync(app, api, DateTimeOffset.UtcNow.AddSeconds(20));

        api.RefreshResult = FakeAuthApi.SignedIn(DateTimeOffset.UtcNow.AddMinutes(15));

        using var response = await browser.GetAsync("/search");

        // Renewing early is what keeps the race out of the page load: the request that would have failed is the one
        // that renews instead.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Single(api.Refreshes);
    }

    [Fact]
    public async Task ATokenWithTimeLeft_IsLeftAlone()
    {
        var api = new FakeAuthApi();
        using var app = new WebApp(services => services.AddSingleton<IAuthApi>(api));
        using var browser = await SignInAsync(app, api, DateTimeOffset.UtcNow.AddMinutes(10));

        api.RefreshResult = FakeAuthApi.SignedIn(DateTimeOffset.UtcNow.AddMinutes(10));

        using var response = await browser.GetAsync("/search");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(api.Refreshes);
        Assert.DoesNotContain(
            response.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [],
            cookie => cookie.StartsWith($"{AuthCookie.Scheme}=", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ASignedOutVisitor_IsNeverSentToTheRefreshEndpoint()
    {
        var api = new FakeAuthApi();
        using var app = new WebApp(services => services.AddSingleton<IAuthApi>(api));
        using var browser = app.CreateBrowser();

        using var response = await browser.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(api.Refreshes);
    }

    [Fact]
    public async Task ARefusedRefresh_SignsOut_AndSendsTheVisitorToSignInWithTheUsualMessage()
    {
        var api = new FakeAuthApi();
        using var app = new WebApp(services => services.AddSingleton<IAuthApi>(api));
        using var browser = await SignInAsync(app, api, DateTimeOffset.UtcNow.AddMinutes(-1));

        api.RefreshResult = new AuthOutcome(AuthStatus.SessionExpired);

        using var response = await browser.GetAsync("/search?q=lab");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(
            "/login?returnUrl=%2Fsearch%3Fq%3Dlab&reason=expired",
            response.Headers.Location?.OriginalString);

        // The cookie is cleared in the same response, so the dead session cannot keep producing requests.
        Assert.Contains(
            response.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [],
            cookie => cookie.StartsWith($"{AuthCookie.Scheme}=", StringComparison.Ordinal)
                && cookie.Contains("expires=Thu, 01 Jan 1970", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnUnreachableApi_SignsOutRatherThanServingAPageThatCannotLoad()
    {
        var api = new FakeAuthApi();
        using var app = new WebApp(services => services.AddSingleton<IAuthApi>(api));
        using var browser = await SignInAsync(app, api, DateTimeOffset.UtcNow.AddMinutes(-1));

        api.RefreshResult = new AuthOutcome(AuthStatus.Unavailable);

        var response = await browser.GetAsync("/search");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(
            "/login?returnUrl=%2Fsearch&reason=expired",
            response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task ConcurrentRequests_CauseExactlyOneRefresh()
    {
        var api = new FakeAuthApi();
        using var app = new WebApp(services => services.AddSingleton<IAuthApi>(api));
        using var browser = await SignInAsync(app, api, DateTimeOffset.UtcNow.AddMinutes(-1));

        // The refresh is held open so every request is inside the middleware at the same moment — which is the
        // situation that used to end a working session: rotation makes every loser's token invalid.
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var renewed = FakeAuthApi.SignedIn(
            DateTimeOffset.UtcNow.AddMinutes(15),
            refreshToken: RenewedRefreshToken);

        api.OnRefresh = _ => Task.Run(async () =>
        {
            await gate.Task;

            return renewed;
        });

        var requests = Enumerable.Range(0, 6).Select(_ => browser.GetAsync("/search")).ToArray();

        // Give every request time to reach the middleware before any of them is allowed to finish.
        await Task.Delay(200);
        gate.SetResult();

        var responses = await Task.WhenAll(requests);

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.Single(api.Refreshes);

        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    [Fact]
    public async Task NoTokenReachesThePageOrTheLogs()
    {
        var api = new FakeAuthApi();
        var logs = new CapturedLogs();

        using var app = new WebApp(services =>
        {
            services.AddSingleton<IAuthApi>(api);
            services.AddSingleton<ILoggerProvider>(logs);
        });

        using var browser = await SignInAsync(app, api, DateTimeOffset.UtcNow.AddMinutes(-1));

        var renewed = FakeAuthApi.SignedIn(
            DateTimeOffset.UtcNow.AddMinutes(15),
            refreshToken: RenewedRefreshToken);
        api.RefreshResult = renewed;

        var html = await browser.GetStringAsync("/search");

        // The renewal really happened (so the log line under test is in there), and neither the tokens the session
        // started with nor the ones it was renewed with appear anywhere a person, a log scraper or a screenshot
        // could read them.
        Assert.Single(api.Refreshes);
        Assert.Contains("Renewed the session", logs.Text, StringComparison.Ordinal);

        foreach (var secret in new[]
                 {
                     RefreshToken,
                     RenewedRefreshToken,
                     api.LoginResult.Response!.Token,
                     renewed.Response!.Token
                 })
        {
            Assert.DoesNotContain(secret, html, StringComparison.Ordinal);
            Assert.DoesNotContain(secret, logs.Text, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("Bearer ", html, StringComparison.Ordinal);
    }

    /// <summary>
    /// Signs a browser in with an access token that expires exactly when the test says, through the real sign-in
    /// form — so the cookie under test is the one the app really writes.
    /// </summary>
    private static async Task<HttpClient> SignInAsync(WebApp app, FakeAuthApi api, DateTimeOffset accessExpiresAt)
    {
        api.LoginResult = FakeAuthApi.SignedIn(
            accessExpiresAt,
            refreshToken: RefreshToken,
            refreshExpiresAtUtc: DateTimeOffset.UtcNow.AddDays(7));

        var browser = app.CreateBrowser();

        var response = await BrowserForms.SubmitAsync(
            browser,
            "/login",
            "sign-in",
            new Dictionary<string, string>
            {
                ["Email"] = "owner@example.test",
                ["Password"] = "password1"
            });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        return browser;
    }
}

/// <summary>Collects everything the app logs, so a test can assert that no token ever appears in it.</summary>
internal sealed class CapturedLogs : ILoggerProvider
{
    private readonly ConcurrentQueue<string> _lines = new();

    /// <summary>Every line, in no particular order. Only used for substring assertions.</summary>
    public string Text => string.Join(Environment.NewLine, _lines);

    public ILogger CreateLogger(string categoryName) => new Logger(_lines);

    public void Dispose()
    {
    }

    private sealed class Logger(ConcurrentQueue<string> lines) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            // The formatted message and the exception's message: the two places a token would end up.
            lines.Enqueue($"{formatter(state, exception)} {exception?.Message}");
        }
    }
}
