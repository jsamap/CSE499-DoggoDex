using DoggoDex.Web.Api;

namespace DoggoDex.Web.Auth;

/// <summary>
/// Turns an API <c>401</c> into a trip to the sign-in page: the browser is signed out (the stored token is
/// evidently no longer accepted) and sent to <c>/login?returnUrl=…</c> with a message.
/// </summary>
/// <remarks>
/// <para>
/// The exception is raised deep inside a client (<see cref="HttpProfileApi"/>), inside a component, inside the
/// Blazor endpoint. Handling it here rather than in each page means a new page cannot forget to: a 401 is
/// answered the same way everywhere.
/// </para>
/// <para>
/// Two different stories produce the same redirect. A visitor who was never signed in needs to sign in
/// (<c>reason=required</c>); a visitor whose cookie is still valid but whose token has expired or been
/// rejected is signed out first, so the stale cookie cannot keep producing 401s
/// (<c>reason=expired</c>).
/// </para>
/// </remarks>
public sealed class SignInRedirectMiddleware(RequestDelegate next, ILogger<SignInRedirectMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext httpContext)
    {
        try
        {
            await next(httpContext);
        }
        catch (SignInRequiredException) when (!httpContext.Response.HasStarted)
        {
            var wasSignedIn = httpContext.User.Identity?.IsAuthenticated == true;

            if (wasSignedIn)
            {
                // The cookie exists but its token no longer works. Clear it, or every page keeps asking the
                // API with the same dead token.
                await AuthCookie.SignOutAsync(httpContext);
            }

            var target = ReturnUrl.Login(
                CookieAuthExtensions.ReturnUrlOf(httpContext.Request),
                wasSignedIn ? "expired" : "required");

            logger.LogInformation(
                "The API answered 401; redirecting to {Target} (signed in: {WasSignedIn}).",
                target,
                wasSignedIn);

            httpContext.Response.Redirect(target);
        }
    }
}
