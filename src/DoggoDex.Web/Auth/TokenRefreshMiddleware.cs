using DoggoDex.Web.Api;

namespace DoggoDex.Web.Auth;

/// <summary>
/// Renews the session before the page is rendered, so a visitor never sees a page that could not load its data
/// (DOG-9).
/// </summary>
/// <remarks>
/// <para>
/// It runs after authentication and <b>before</b> anything that starts a response. When the access token in the
/// cookie has expired — or is within <see cref="Window"/> of it — the refresh token is exchanged for a new pair, the
/// cookie is re-issued with the new claims, and the request continues with the new identity. So the page the visitor
/// asked for is served by a request that already holds a working token.
/// </para>
/// <para>
/// When the refresh is refused the session is over: the cookie is cleared and the browser is sent to
/// <c>/login?returnUrl=…&amp;reason=expired</c>, the same place and the same message an API <c>401</c> produces. A
/// custom <c>fetch</c> or a script is never needed — this is a server-side middleware, so the pages stay static and
/// work with scripting off.
/// </para>
/// </remarks>
public sealed class TokenRefreshMiddleware(
    RequestDelegate next,
    RefreshCoordinator coordinator,
    TimeProvider clock,
    ILogger<TokenRefreshMiddleware> logger)
{
    /// <summary>
    /// How early a token is renewed. A minute is longer than a page load takes and shorter than the access token's
    /// life, so the renewal happens on a request that was going to happen anyway rather than on a failed one.
    /// </summary>
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Paths that must not renew on the way in. Signing in must not depend on a session, and signing out has to
    /// hand the <em>current</em> refresh token to the API — renewing first would revoke the very token being
    /// presented for revocation and leave the old one alive.
    /// </summary>
    private static readonly string[] Exempt =
    [
        AuthCookie.LoginPath,
        "/register",
        AuthEndpoints.LogoutPath
    ];

    public async Task InvokeAsync(HttpContext httpContext)
    {
        if (NeedsRefresh(httpContext) is not { } session)
        {
            await next(httpContext);
            return;
        }

        var outcome = await coordinator.RefreshAsync(session.RefreshToken, httpContext.RequestAborted);

        if (outcome is { IsSuccess: true, Response: { } renewed })
        {
            // Re-issue the cookie first: even if the page later fails, the browser already holds the new pair.
            await AuthCookie.SignInAsync(httpContext, renewed);

            // The rest of this request has to see the renewed identity, not the expired one authentication resolved.
            httpContext.User = AuthCookie.Principal(renewed);

            // The user id, never a token: this line has to be safe to paste into a bug report.
            logger.LogInformation(
                "Renewed the session for {UserId}.",
                AuthClaims.SubjectOf(httpContext.User));

            await next(httpContext);
            return;
        }

        await SignOutAsync(httpContext, outcome.Status);
    }

    /// <summary>
    /// The session that has to be renewed on this request, or null when nothing needs doing: anonymous, exempt path,
    /// no refresh token to renew with, or an access token with time left on it.
    /// </summary>
    private Session? NeedsRefresh(HttpContext httpContext)
    {
        if (httpContext.User.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        if (IsExempt(httpContext.Request.Path))
        {
            return null;
        }

        if (AuthClaims.TokenOf(httpContext.User) is not { } accessToken
            || AuthClaims.RefreshTokenOf(httpContext.User) is not { } refreshToken)
        {
            // A cookie written before refresh existed, or one that never carried a token. Nothing to renew with, and
            // the existing per-request token store already reports "no token" to the API clients.
            return null;
        }

        var expiresAt = ApiToken.ExpiresAtUtc(accessToken);

        // An unreadable expiry is treated as expired: the token cannot be trusted to be valid, and a needless
        // renewal costs one API call.
        if (expiresAt is { } expiry && expiry - clock.GetUtcNow() > Window)
        {
            return null;
        }

        return new Session(refreshToken);
    }

    private async Task SignOutAsync(HttpContext httpContext, AuthStatus status)
    {
        await AuthCookie.SignOutAsync(httpContext);

        var target = ReturnUrl.Login(
            CookieAuthExtensions.ReturnUrlOf(httpContext.Request),
            "expired");

        // Status, not tokens: this is what makes "why was I signed out" answerable from a log.
        logger.LogInformation(
            "The session could not be renewed ({Status}); redirecting to {Target}.",
            status,
            target);

        if (!httpContext.Response.HasStarted)
        {
            httpContext.Response.Redirect(target);
        }
    }

    private static bool IsExempt(PathString path)
    {
        // A static asset never needs a session, and renewing one on a stylesheet request would be a write for a
        // cache hit. Extensions are the same test MapStaticAssets makes.
        if (path.HasValue && Path.HasExtension(path.Value))
        {
            return true;
        }

        foreach (var exempt in Exempt)
        {
            if (path.StartsWithSegments(exempt, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The minimum a renewal needs: the token to present. Kept private so nothing else can reach it.</summary>
    private sealed record Session(string RefreshToken);
}
