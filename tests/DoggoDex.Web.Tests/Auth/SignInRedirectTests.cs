using System.Net;
using DoggoDex.Web.Api;
using DoggoDex.Web.Tests.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace DoggoDex.Web.Tests.Auth;

/// <summary>
/// What a page does when the API says <c>401</c>. It is not a 500, not an empty page and not a retry card: the
/// visitor is signed out if they had a cookie, and sent to <c>/login?returnUrl=…</c> with a reason the sign-in
/// page can explain.
/// </summary>
public class SignInRedirectTests
{
    [Fact]
    public async Task AnApi401_SendsAnAnonymousVisitorToSignIn_WithThePageTheyWanted()
    {
        using var app = new WebApp(services => services.AddSingleton<IProfileApi, UnauthorizedProfileApi>());
        using var browser = app.CreateBrowser();

        var response = await browser.GetAsync("/search?q=lab");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(
            "/login?returnUrl=%2Fsearch%3Fq%3Dlab&reason=required",
            response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task OutsideDevelopment_AnApi401_IsStillARedirect_NotA500()
    {
        // The exception handler exists only outside Development, and it is registered before this middleware so
        // that the redirect sees the exception first. When the order was the other way round, /search answered
        // 500 on a Staging deployment while every Development run redirected correctly.
        using var app = new WebApp(
            services => services.AddSingleton<IProfileApi, UnauthorizedProfileApi>(),
            environment: "Staging");
        using var browser = app.CreateBrowser();

        var response = await browser.GetAsync("/search?q=lab");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(
            "/login?returnUrl=%2Fsearch%3Fq%3Dlab&reason=required",
            response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task AnApi401_OnAProfilePage_KeepsTheSlugInTheReturnUrl()
    {
        using var app = new WebApp(services => services.AddSingleton<IProfileApi, UnauthorizedProfileApi>());
        using var browser = app.CreateBrowser();

        var response = await browser.GetAsync("/p/sky-the-lab");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(
            "/login?returnUrl=%2Fp%2Fsky-the-lab&reason=required",
            response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task AnApi401_ForAVisitorWhoIsStillSignedIn_ClearsTheCookieAndSaysTheSessionExpired()
    {
        // The cookie is still valid to this app, but the API no longer accepts its token: the session has to
        // end here, or every page would keep asking the API with a dead token.
        using var app = new WebApp(services =>
        {
            services.AddSingleton<IProfileApi, UnauthorizedProfileApi>();
            services.AddAuthentication().AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, StaleSignInHandler>(
                StaleSignInHandler.SchemeName,
                _ => { });
            services.Configure<Microsoft.AspNetCore.Authentication.AuthenticationOptions>(
                options => options.DefaultAuthenticateScheme = StaleSignInHandler.SchemeName);
        });
        using var browser = app.CreateBrowser();

        var response = await browser.GetAsync("/search");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(
            "/login?returnUrl=%2Fsearch&reason=expired",
            response.Headers.Location?.OriginalString);

        // The sign-out itself: a deletion cookie for the auth cookie.
        Assert.Contains(
            response.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [],
            cookie => cookie.StartsWith("DoggoDex.Auth=", StringComparison.Ordinal));
    }
}
