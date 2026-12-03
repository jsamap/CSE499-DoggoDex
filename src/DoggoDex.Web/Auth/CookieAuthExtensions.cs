using DoggoDex.Web.Api;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DoggoDex.Web.Auth;

/// <summary>
/// Sign-in for the web app: an encrypted cookie the browser holds, with the API's JWT inside it.
/// </summary>
/// <remarks>
/// The browser never sees the token. <c>/login</c> posts to this app, this app posts to
/// <c>POST /api/auth/login</c>, and the JWT that comes back is written into the cookie ticket. Every later
/// API call presents it from <see cref="HttpContextApiTokenStore"/>, so nothing has to be stored in
/// <c>localStorage</c> and no script on the page can read it (the cookie is HttpOnly).
/// </remarks>
public static class CookieAuthExtensions
{
    /// <summary>
    /// Registers cookie authentication plus authorization and the cascading state NavMenu needs.
    /// </summary>
    /// <param name="environment">
    /// Decides the <c>Secure</c> flag: always on outside Development, so the cookie can never travel over
    /// plain HTTP in a deployment, while local <c>http://localhost</c> runs keep working.
    /// </param>
    public static IServiceCollection AddDoggoDexAuth(
        this IServiceCollection services,
        IHostEnvironment environment)
    {
        services
            .AddAuthentication(AuthCookie.Scheme)
            .AddCookie(AuthCookie.Scheme, options =>
            {
                options.Cookie.Name = AuthCookie.Scheme;

                // No script can read the session, which is the whole point of keeping the JWT here.
                options.Cookie.HttpOnly = true;

                // Lax, not Strict: the browser still sends the cookie when a visitor arrives from a link
                // (a shared profile URL, a Render health check that follows a redirect), while a cross-site
                // form post still cannot carry it.
                options.Cookie.SameSite = SameSiteMode.Lax;

                options.Cookie.SecurePolicy = environment.IsDevelopment()
                    ? CookieSecurePolicy.SameAsRequest
                    : CookieSecurePolicy.Always;

                options.LoginPath = AuthCookie.LoginPath;
                options.LogoutPath = AuthEndpoints.LogoutPath;

                // Every sign-in sets its own ExpiresUtc from the JWT (AuthCookie.Properties), so this is only
                // a ceiling for a ticket that somehow arrives without one. No sliding: extending a session
                // past the token's expiry would leave the browser holding a cookie the API rejects.
                options.ExpireTimeSpan = AuthCookie.FallbackLifetime;
                options.SlidingExpiration = false;

                options.Events = new CookieAuthenticationEvents
                {
                    OnRedirectToLogin = context =>
                    {
                        context.Response.Redirect(ReturnUrl.Login(ReturnUrlOf(context.Request), "required"));
                        return Task.CompletedTask;
                    },
                    OnRedirectToAccessDenied = context =>
                    {
                        context.Response.Redirect("/not-found");
                        return Task.CompletedTask;
                    }
                };
            });

        services.AddAuthorization();

        // NavMenu and every AuthorizeView need the current user as cascading state. Static rendering does not
        // provide it implicitly the way a circuit does.
        services.AddCascadingAuthenticationState();

        // HttpContextApiTokenStore reads the current request through this; Program.cs also registers it, and
        // AddHttpContextAccessor is idempotent, so a host that only calls this one still works.
        services.AddHttpContextAccessor();

        // DOG-9: the renewal machinery. The coordinator is a singleton because it is the shared state that makes
        // "one refresh per session" true across concurrent requests; the middleware reads the clock through
        // TimeProvider so its window can be tested without sleeping. TryAdd means a host that already registered a
        // clock (the API does, for the lockout) keeps its own.
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<RefreshCoordinator>();

        return services;
    }

    /// <summary>
    /// Renews a session whose access token is expired or about to be (DOG-9). Place it after
    /// <c>UseAuthentication</c> — it needs <see cref="HttpContext.User"/> — and before anything that can start a
    /// response.
    /// </summary>
    public static IApplicationBuilder UseTokenRefresh(this IApplicationBuilder app) =>
        app.UseMiddleware<TokenRefreshMiddleware>();

    /// <summary>
    /// Sends an API 401 to the sign-in page instead of letting it escape as a 500.
    /// </summary>
    /// <remarks>
    /// Place it first in the pipeline, before the exception handler: it is a <em>catch</em>, so it has to be
    /// outside everything that can throw <see cref="SignInRequiredException"/> — including the Blazor
    /// endpoint that renders the page.
    /// </remarks>
    public static IApplicationBuilder UseSignInRedirect(this IApplicationBuilder app) =>
        app.UseMiddleware<SignInRedirectMiddleware>();

    /// <summary>The current path and query, which is where a signed-out visitor should land afterwards.</summary>
    public static string ReturnUrlOf(HttpRequest request) =>
        $"{request.PathBase}{request.Path}{request.QueryString}";
}
