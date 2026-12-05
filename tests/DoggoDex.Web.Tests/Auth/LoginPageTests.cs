using System.Net;
using DoggoDex.Shared.Models;
using DoggoDex.Web.Api;
using DoggoDex.Web.Auth;
using DoggoDex.Web.Tests.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;

namespace DoggoDex.Web.Tests.Auth;

/// <summary>
/// The sign-in page and the cookie it writes, exercised over HTTP so the assertions are about what a browser
/// actually receives: the status, the redirect, and the <c>Set-Cookie</c> flags.
/// </summary>
public class LoginPageTests
{
    [Fact]
    public async Task TheSignInPage_OffersAnEmailAndPasswordForm()
    {
        using var app = new WebApp();
        using var browser = app.CreateBrowser();

        var response = await browser.GetAsync("/login");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("name=\"Email\"", html, StringComparison.Ordinal);
        Assert.Contains("name=\"Password\"", html, StringComparison.Ordinal);
        Assert.Contains("Sign up", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RefusedCredentials_ReportWhyAndIssueNoCookie()
    {
        var api = new FakeAuthApi();
        using var app = new WebApp(services => services.AddSingleton<IAuthApi>(api));
        using var browser = app.CreateBrowser();

        var response = await BrowserForms.SubmitAsync(
            browser,
            "/login",
            "sign-in",
            new Dictionary<string, string>
            {
                ["Email"] = "owner@example.test",
                ["Password"] = "wrong-password"
            });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("was not accepted", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.DoesNotContain(
            response.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [],
            cookie => cookie.StartsWith("DoggoDex.Auth=", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnEmptyForm_IsRejectedWithoutCallingTheApi()
    {
        var api = new FakeAuthApi();
        using var app = new WebApp(services => services.AddSingleton<IAuthApi>(api));
        using var browser = app.CreateBrowser();

        var response = await BrowserForms.SubmitAsync(
            browser,
            "/login",
            "sign-in",
            new Dictionary<string, string>
            {
                ["Email"] = "",
                ["Password"] = ""
            });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(api.Logins);
    }

    [Fact]
    public async Task AcceptedCredentials_WriteAnHttpOnlyLaxCookieThatExpiresWithTheSession()
    {
        var expiresAt = DateTimeOffset.UtcNow.AddHours(3);

        // DOG-9: the cookie now ends with the refresh token, because that is the last moment the session can be
        // renewed. It deliberately outlives the access token, which is the whole point of the change.
        var refreshExpiresAt = DateTimeOffset.UtcNow.AddDays(7);
        var api = new FakeAuthApi
        {
            LoginResult = FakeAuthApi.SignedIn(expiresAt, refreshExpiresAtUtc: refreshExpiresAt)
        };

        using var app = new WebApp(services => services.AddSingleton<IAuthApi>(api));
        using var browser = app.CreateBrowser();

        var response = await BrowserForms.SubmitAsync(
            browser,
            "/login?returnUrl=%2Fsearch%3Fq%3Dlab",
            "sign-in",
            new Dictionary<string, string>
            {
                ["Email"] = "owner@example.test",
                ["Password"] = "password1"
            });

        // Post/redirect/get, back to what the visitor originally asked for.
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/search?q=lab", response.Headers.Location?.OriginalString);

        var cookie = AuthCookieFrom(response);

        Assert.True(cookie.HttpOnly, "The auth cookie must not be readable by script.");
        Assert.Equal(Microsoft.Net.Http.Headers.SameSiteMode.Lax, cookie.SameSite);
        Assert.NotNull(cookie.Expires);
        Assert.Equal(refreshExpiresAt.ToUnixTimeSeconds(), cookie.Expires!.Value.ToUnixTimeSeconds());
        Assert.True(
            cookie.Expires!.Value > expiresAt,
            "The session must outlive one access token, or it could never be renewed.");

        // The token itself never reaches the page — asserted as a JWT shape, not as the letters "eyJ". The nav's
        // antiforgery field is a long random base64 blob, and one run in a few hundred happens to contain those
        // three characters: a literal check fails on a page that is perfectly fine (see the same assertion in
        // Account/MyProfilePageTests).
        var html = await (await browser.GetAsync("/search")).Content.ReadAsStringAsync();
        Assert.DoesNotMatch(@"eyJ[A-Za-z0-9_-]{5,}\.[A-Za-z0-9_-]{5,}\.", html);
        Assert.DoesNotContain("Bearer ", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://evil.example/steal")]
    [InlineData("//evil.example")]
    [InlineData("/\\evil.example")]
    public async Task AnExternalReturnUrl_IsNeverFollowed(string returnUrl)
    {
        var api = new FakeAuthApi { LoginResult = FakeAuthApi.SignedIn(DateTimeOffset.UtcNow.AddHours(1)) };

        using var app = new WebApp(services => services.AddSingleton<IAuthApi>(api));
        using var browser = app.CreateBrowser();

        var response = await BrowserForms.SubmitAsync(
            browser,
            $"/login?returnUrl={Uri.EscapeDataString(returnUrl)}",
            "sign-in",
            new Dictionary<string, string>
            {
                ["Email"] = "owner@example.test",
                ["Password"] = "password1"
            });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task TheSignInPage_ExplainsAnExpiredSession()
    {
        using var app = new WebApp();
        using var browser = app.CreateBrowser();

        var html = await browser.GetStringAsync("/login?reason=expired");

        Assert.Contains("Your session expired", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Registering_SignsTheNewAccountIn_WithTheRoleItChose()
    {
        var expiresAt = DateTimeOffset.UtcNow.AddHours(2);

        // DOG-9: the browser cookie now ends with the refresh token, not with the access token it can renew —
        // so the assertion below pins the cookie to an exact instant that is deliberately *not* the token's.
        var refreshExpiresAt = DateTimeOffset.UtcNow.AddDays(7);
        var api = new FakeAuthApi
        {
            RegisterResult = FakeAuthApi.SignedIn(
                expiresAt,
                UserRole.Community,
                "newcomer@example.test",
                refreshExpiresAtUtc: refreshExpiresAt)
        };

        using var app = new WebApp(services => services.AddSingleton<IAuthApi>(api));
        using var browser = app.CreateBrowser();

        var response = await BrowserForms.SubmitAsync(
            browser,
            "/register",
            "register",
            new Dictionary<string, string>
            {
                ["Email"] = "newcomer@example.test",
                ["Password"] = "password1",
                ["Role"] = nameof(UserRole.Community)
            });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", response.Headers.Location?.OriginalString);
        Assert.Equal(UserRole.Community, Assert.Single(api.Registrations).Role);
        Assert.Equal(
            refreshExpiresAt.ToUnixTimeSeconds(),
            AuthCookieFrom(response).Expires!.Value.ToUnixTimeSeconds());
    }

    [Fact]
    public async Task RegisteringAsAnAdmin_IsRefusedBeforeTheApiIsAsked()
    {
        var api = new FakeAuthApi();
        using var app = new WebApp(services => services.AddSingleton<IAuthApi>(api));
        using var browser = app.CreateBrowser();

        var response = await BrowserForms.SubmitAsync(
            browser,
            "/register",
            "register",
            new Dictionary<string, string>
            {
                ["Email"] = "sneaky@example.test",
                ["Password"] = "password1",
                ["Role"] = nameof(UserRole.Admin)
            });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(api.Registrations);
        Assert.Contains("joining", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    private static SetCookieHeaderValue AuthCookieFrom(HttpResponseMessage response)
    {
        var values = response.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? cookies.ToList()
            : [];

        var auth = SetCookieHeaderValue.ParseList(values)
            .FirstOrDefault(cookie => cookie.Name == AuthCookie.Scheme);

        return auth ?? throw new InvalidOperationException(
            $"No {AuthCookie.Scheme} cookie in the response. Set-Cookie values:{Environment.NewLine}" +
            string.Join(Environment.NewLine, values));
    }
}
