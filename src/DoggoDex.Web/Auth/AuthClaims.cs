using System.Security.Claims;
using DoggoDex.Shared.Auth;
using DoggoDex.Shared.Models;

namespace DoggoDex.Web.Auth;

/// <summary>
/// The claims the web app keeps about a signed-in user, chosen to match the ones the API already puts in
/// its JWT (<c>DoggoDex.Api.Auth.TokenService</c>): <c>sub</c>, <c>email</c>, <c>role</c>. Reusing the same
/// names means a claim read from the cookie and a claim read from the token cannot disagree.
/// </summary>
public static class AuthClaims
{
    /// <summary>The user's id, as a string GUID (the API's <c>sub</c>).</summary>
    public const string Subject = "sub";

    /// <summary>The user's e-mail address. Also the display name: the API stores no separate one.</summary>
    public const string Email = "email";

    /// <summary>The user's <see cref="UserRole"/> name: Owner, Establishment, Community or Admin.</summary>
    public const string Role = "role";

    /// <summary>
    /// The raw JWT, carried inside the encrypted auth ticket so every API call can present it. It never
    /// leaves the server: the ticket is HttpOnly, and the token is only ever read back into an
    /// <c>Authorization</c> header by <see cref="Api.BearerTokenHandler"/>.
    /// </summary>
    public const string Token = "doggo:jwt";

    /// <summary>
    /// The opaque refresh token (DOG-9), inside the same encrypted ticket as <see cref="Token"/>. It exists so a
    /// session can outlive one access token; it is read only by <see cref="TokenRefreshMiddleware"/> and by the
    /// sign-out endpoint, and it is never rendered into a page or written to a log.
    /// </summary>
    public const string RefreshToken = "doggo:refresh";

    /// <summary>
    /// When <see cref="RefreshToken"/> stops being accepted, as a round-trip (<c>O</c>) string. Stored as text so the
    /// ticket carries the instant exactly as the API sent it; <see cref="AuthCookie"/> is what turns it back into a
    /// date for the cookie's own <c>Expires</c>.
    /// </summary>
    public const string RefreshExpiresAt = "doggo:refresh-exp";

    /// <summary>
    /// The identity behind a successful <c>POST /api/auth/login</c> or <c>/register</c>. The role claim
    /// doubles as the role claim type, so <c>[Authorize(Roles = "Owner")]</c> and
    /// <see cref="ClaimsPrincipal.IsInRole"/> work without a second mapping.
    /// </summary>
    public static ClaimsIdentity Identity(AuthResponse response, string token)
    {
        var identity = new ClaimsIdentity(
            [
                new Claim(Subject, response.User.Id.ToString()),
                new Claim(Email, response.User.Email),
                new Claim(Role, response.User.Role.ToString()),
                new Claim(Token, token)
            ],
            authenticationType: AuthCookie.Scheme,
            nameType: Email,
            roleType: Role)
        {
            // A cookie is per-user, so the label only has to be useful in logs and debugging.
            Label = response.User.Email
        };

        // DOG-9: the refresh token rides in the same encrypted ticket. Added only when the API sent one, so a
        // response from an API that does not know about refresh still produces a usable cookie.
        if (!string.IsNullOrWhiteSpace(response.RefreshToken))
        {
            identity.AddClaim(new Claim(RefreshToken, response.RefreshToken));
        }

        if (response.RefreshExpiresAtUtc != default)
        {
            identity.AddClaim(new Claim(
                RefreshExpiresAt,
                DateTime.SpecifyKind(response.RefreshExpiresAtUtc, DateTimeKind.Utc).ToString("O")));
        }

        return identity;
    }

    /// <summary>
    /// The refresh token for this session, or null when there is none — signed out, or a cookie written before
    /// refresh existed. Callers treat null as "this session cannot be renewed".
    /// </summary>
    public static string? RefreshTokenOf(ClaimsPrincipal? user)
    {
        var token = user?.FindFirst(RefreshToken)?.Value;

        return string.IsNullOrWhiteSpace(token) ? null : token;
    }

    /// <summary>When the refresh token stops being accepted, or null when the claim is absent or unparseable.</summary>
    public static DateTimeOffset? RefreshExpiresAtOf(ClaimsPrincipal? user) =>
        DateTimeOffset.TryParse(
            user?.FindFirst(RefreshExpiresAt)?.Value,
            System.Globalization.CultureInfo.InvariantCulture,

            // The claim is written with "O", which carries the offset, so no style adjustment is needed — and
            // RoundtripKind is not a valid style for DateTimeOffset.
            System.Globalization.DateTimeStyles.None,
            out var expires)
            ? expires
            : null;

    /// <summary>The API token for this user, or null while nobody is signed in or the claim is missing.</summary>
    public static string? TokenOf(ClaimsPrincipal? user)
    {
        var token = user?.FindFirst(Token)?.Value;

        return string.IsNullOrWhiteSpace(token) ? null : token;
    }

    /// <summary>What NavMenu shows for a signed-in user: the e-mail, which is all the API records.</summary>
    public static string? DisplayName(ClaimsPrincipal? user)
    {
        var email = user?.FindFirst(Email)?.Value;

        return string.IsNullOrWhiteSpace(email) ? null : email;
    }

    /// <summary>
    /// The subject as a <see cref="Guid"/> when it parses, which is what the API's ids are. Null for a
    /// missing or malformed claim rather than an exception: this only drives display decisions.
    /// </summary>
    public static Guid? SubjectOf(ClaimsPrincipal? user) =>
        Guid.TryParse(user?.FindFirst(Subject)?.Value, out var id) ? id : null;

    /// <summary>The stored role, or null when the claim is absent or not a known <see cref="UserRole"/>.</summary>
    public static UserRole? RoleOf(ClaimsPrincipal? user) =>
        Enum.TryParse<UserRole>(user?.FindFirst(Role)?.Value, ignoreCase: true, out var role) ? role : null;
}
