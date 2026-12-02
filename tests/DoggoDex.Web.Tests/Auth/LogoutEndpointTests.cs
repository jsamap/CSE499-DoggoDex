using System.Net;
using DoggoDex.Web.Api;
using DoggoDex.Web.Tests.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace DoggoDex.Web.Tests.Auth;

/// <summary>
/// Signing out. It has to be a POST — a GET can be triggered by a prefetch, an image tag or a link in an e-mail
/// — and it has to carry an antiforgery token, so another site cannot sign the visitor out either.
/// </summary>
public class LogoutEndpointTests
{
    [Fact]
    public async Task SignOut_IsNotSomethingAGetCanDo()
    {
        using var app = new WebApp();
        using var browser = app.CreateBrowser();

        var response = await browser.GetAsync("/logout");

        // No GET route exists for /logout, so this falls through to the Blazor router's not-found page: the
        // only thing a link, a prefetch or an image tag can achieve is a 404. Signing out needs the form.
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Null(response.Headers.Location);
        Assert.DoesNotContain(
            response.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [],
            cookie => cookie.StartsWith("DoggoDex.Auth=", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AFormPostWithoutAnAntiforgeryToken_IsRejectedAndKeepsTheSession()
    {
        using var app = new WebApp();
        using var browser = app.CreateBrowser();

        var response = await BrowserForms.PostEndpointAsync(
            browser,
            "/logout",
            new Dictionary<string, string>());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        // Still signed in as far as the app is concerned: no deletion cookie was handed out.
        Assert.DoesNotContain(
            response.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [],
            cookie => cookie.StartsWith("DoggoDex.Auth=;", StringComparison.Ordinal)
                || cookie.Contains("DoggoDex.Auth=; expires=Thu, 01 Jan 1970", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SigningOutWithARealFormPost_ClearsTheCookieAndGoesHome()
    {
        var expiresAt = DateTimeOffset.UtcNow.AddHours(3);
        var api = new FakeAuthApi { LoginResult = FakeAuthApi.SignedIn(expiresAt) };

        using var app = new WebApp(services => services.AddSingleton<IAuthApi>(api));
        using var browser = app.CreateBrowser();

        var signIn = await BrowserForms.SubmitAsync(
            browser,
            "/login",
            "sign-in",
            new Dictionary<string, string>
            {
                ["Email"] = "owner@example.test",
                ["Password"] = "password1"
            });

        Assert.Equal(HttpStatusCode.Redirect, signIn.StatusCode);

        // The nav now offers Sign out, which is where a browser gets the antiforgery token from.
        var signedInPage = await browser.GetStringAsync("/search");
        Assert.Contains("Sign out", signedInPage, StringComparison.Ordinal);

        var token = await BrowserForms.AntiforgeryTokenAsync(browser, "/search");

        var signOut = await BrowserForms.PostEndpointAsync(
            browser,
            "/logout",
            new Dictionary<string, string> { [AntiforgeryField.Name] = token });

        Assert.Equal(HttpStatusCode.Redirect, signOut.StatusCode);
        Assert.Equal("/", signOut.Headers.Location?.OriginalString);

        Assert.Contains(
            signOut.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [],
            cookie => cookie.StartsWith("DoggoDex.Auth=", StringComparison.Ordinal)
                && cookie.Contains("expires=Thu, 01 Jan 1970", StringComparison.Ordinal));

        var signedOutPage = await browser.GetStringAsync("/search");
        Assert.DoesNotContain("Sign out", signedOutPage, StringComparison.Ordinal);
    }
}
