namespace DoggoDex.Web.Api;

/// <summary>
/// The real token store: whoever is signed in on <em>this</em> request, falling back to
/// <c>Api:AccessToken</c> in Development.
/// </summary>
/// <remarks>
/// Registered as a <b>singleton</b> and reads <see cref="IHttpContextAccessor.HttpContext"/> on every
/// <see cref="Token"/> read. That combination is deliberate: <see cref="BearerTokenHandler"/> is shared by
/// every client for the lifetime of the application, so it must never hold a scoped dependency (a captured
/// scoped service is a captive dependency and the classic way for two requests to end up sharing one
/// identity). <see cref="IHttpContextAccessor"/> is itself singleton and resolves through an
/// <c>AsyncLocal</c>, so a singleton reading it still sees the current request's user — and nothing else's.
/// </remarks>
public sealed class HttpContextApiTokenStore(
    IHttpContextAccessor accessor,
    IConfiguration configuration,
    IHostEnvironment environment) : IApiTokenStore
{
    /// <summary>
    /// The signed-in user's JWT, else the Development stand-in, else null. The cookie always wins: if
    /// somebody is signed in, that is whose token goes on the wire, whatever <c>Api:AccessToken</c> says.
    /// </summary>
    public string? Token =>
        Auth.AuthClaims.TokenOf(accessor.HttpContext?.User)
        ?? ApiConfiguration.AccessTokenOrNull(configuration, environment);
}
