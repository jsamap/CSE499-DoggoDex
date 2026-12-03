using System.Security.Claims;
using DoggoDex.Shared.Auth;
using DoggoDex.Web.Api;
using Microsoft.AspNetCore.Authentication;

namespace DoggoDex.Web.Auth;

/// <summary>
/// The one place a signed-in session is produced: the claims, the ticket, and the lifetime that ties the
/// browser cookie to the API's JWT. Both <c>/login</c> and <c>/register</c> sign in through here, so the two
/// cannot end up with different cookies.
/// </summary>
public static class AuthCookie
{
    /// <summary>
    /// The authentication scheme and the cookie name. The name is prefixed because a bare "Auth" collides
    /// with nothing but tells a reader nothing on the wire.
    /// </summary>
    public const string Scheme = "DoggoDex.Auth";

    /// <summary>Where an unauthenticated browser is sent. Also the cookie handler's <c>LoginPath</c>.</summary>
    public const string LoginPath = "/login";

    /// <summary>The fallback lifetime, used only if a configured session somehow arrives without an expiry.</summary>
    public static readonly TimeSpan FallbackLifetime = TimeSpan.FromHours(12);

    /// <summary>
    /// When the session ends (DOG-9): the refresh token's own expiry, because that is the last moment the session
    /// can be renewed. A cookie that died with the access token would sign everybody out every fifteen minutes.
    /// </summary>
    /// <remarks>
    /// The fallbacks are unchanged and in the same order: the JWT's <c>exp</c> (which the token writer rounded to
    /// seconds), then <see cref="AuthResponse.ExpiresAtUtc"/>, then <see cref="FallbackLifetime"/>. So a response
    /// carrying no refresh token still produces exactly the cookie it used to.
    /// </remarks>
    public static DateTimeOffset ExpiresAt(AuthResponse response) =>
        AsUtc(response.RefreshExpiresAtUtc)
        ?? ApiToken.ExpiresAtUtc(response.Token)
        ?? AsUtc(response.ExpiresAtUtc)
        ?? DateTimeOffset.UtcNow.Add(FallbackLifetime);

    /// <summary>
    /// The ticket properties. Setting <see cref="AuthenticationProperties.ExpiresUtc"/> is what makes the
    /// cookie carry an <c>Expires</c> attribute, so the browser drops it at the same moment the API's token
    /// stops being accepted.
    /// </summary>
    public static AuthenticationProperties Properties(AuthResponse response) => new()
    {
        ExpiresUtc = ExpiresAt(response),
        IsPersistent = true,
        // Without this the handler can silently extend a sliding session past the token's expiry.
        AllowRefresh = false
    };

    /// <summary>The claims principal for a successful login or registration.</summary>
    public static ClaimsPrincipal Principal(AuthResponse response) =>
        new(AuthClaims.Identity(response, response.Token));

    /// <summary>
    /// Writes the auth cookie for <paramref name="response"/> onto <paramref name="httpContext"/>. The scheme
    /// is named explicitly rather than resolved as the default, so a host that configures several schemes
    /// still ends up with this one's cookie.
    /// </summary>
    public static Task SignInAsync(HttpContext httpContext, AuthResponse response) =>
        httpContext.SignInAsync(Scheme, Principal(response), Properties(response));

    /// <summary>Clears the auth cookie. Used by <c>POST /logout</c> and when the API rejects a stale token.</summary>
    public static Task SignOutAsync(HttpContext httpContext) => httpContext.SignOutAsync(Scheme);

    private static DateTimeOffset? AsUtc(DateTime value) => value switch
    {
        // An unset ExpiresAtUtc means the caller has no expiry to offer; the fallback covers it.
        { Ticks: 0 } => null,

        // The API always sends UTC; Unspecified would otherwise be read as local time and shift the session.
        { Kind: DateTimeKind.Utc } => new DateTimeOffset(value),
        { Kind: DateTimeKind.Local } => new DateTimeOffset(value.ToUniversalTime()),
        _ => new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc))
    };
}
