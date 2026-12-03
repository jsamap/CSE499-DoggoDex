using DoggoDex.Shared.Auth;

namespace DoggoDex.Web.Api;

/// <summary>
/// The two auth endpoints the web app calls on the API's behalf. Both are anonymous on the API side and both
/// answer with an <see cref="AuthResponse"/> holding a JWT, which the caller stores in the auth cookie — the
/// browser never sees it.
/// </summary>
/// <remarks>
/// There is deliberately no mock implementation. Auth is the boundary that decides whose claims every later
/// request carries, so a stand-in would create a signed-in session with no token behind it: the cookie would
/// exist and every API call would still 401. With <c>Api:UseMocks=true</c> the pages work from seeded data and
/// this client is simply not exercised — signing in there reports that the sign-in service is unreachable.
/// </remarks>
public interface IAuthApi
{
    /// <summary><c>POST api/auth/login</c>. 401 means the e-mail/password pair was refused.</summary>
    Task<AuthOutcome> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// <c>POST api/auth/register</c>. 409 means the e-mail is already taken; 400 means the request failed
    /// the API's validation (which mirrors the DataAnnotations on <see cref="RegisterRequest"/>).
    /// </summary>
    Task<AuthOutcome> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// <c>POST api/auth/refresh</c> (DOG-9): exchanges the session's refresh token for a new access token and a new
    /// refresh token. <see cref="AuthStatus.SessionExpired"/> means the session is over for good — the API refuses
    /// unknown, expired, revoked and already-rotated tokens identically, on purpose.
    /// </summary>
    Task<AuthOutcome> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default);

    /// <summary>
    /// <c>POST api/auth/logout</c> (DOG-9): revokes the refresh token at the API. Best effort by contract — the
    /// local sign-out must succeed whether or not this does, because a browser must never be stuck signed in
    /// waiting for a server it cannot reach. Returns whether the API accepted it.
    /// </summary>
    Task<bool> LogoutAsync(string refreshToken, CancellationToken cancellationToken = default);
}

/// <summary>How a sign-in or registration ended, in terms the forms can render.</summary>
public enum AuthStatus
{
    /// <summary>200 — a token came back and the caller can sign the browser in.</summary>
    SignedIn,

    /// <summary>401 — wrong e-mail or password. The API does not say which.</summary>
    InvalidCredentials,

    /// <summary>400 — the request failed validation; <see cref="AuthOutcome.Errors"/> says per field.</summary>
    InvalidInput,

    /// <summary>409 — that e-mail is already registered.</summary>
    EmailTaken,

    /// <summary>
    /// 401 from <c>POST api/auth/refresh</c>: the refresh token is unknown, expired, revoked or already rotated.
    /// The session is over and the only way forward is to sign in again.
    /// </summary>
    SessionExpired,

    /// <summary>Anything else (5xx, an unreadable body), or the service could not be reached.</summary>
    Unavailable
}

/// <summary>Result of <see cref="IAuthApi.LoginAsync"/> and <see cref="IAuthApi.RegisterAsync"/>.</summary>
public sealed record AuthOutcome(
    AuthStatus Status,
    AuthResponse? Response = null,
    string? Message = null,
    IReadOnlyDictionary<string, string[]>? Errors = null)
{
    /// <summary>True only when a token is in hand — the one case where signing the browser in is correct.</summary>
    public bool IsSuccess => Status == AuthStatus.SignedIn && Response is { Token.Length: > 0 };

    /// <summary>First validation message for <paramref name="field"/>, or an empty string.</summary>
    public string ErrorFor(string field) =>
        Errors?.FirstOrDefault(entry => string.Equals(entry.Key, field, StringComparison.OrdinalIgnoreCase))
            .Value is { Length: > 0 } messages
            ? messages[0]
            : "";

    /// <summary>A message for the form's own summary line, with a usable default per status.</summary>
    public string Summary => Message ?? Status switch
    {
        AuthStatus.InvalidCredentials => "That e-mail and password combination was not accepted.",
        AuthStatus.EmailTaken => "That e-mail is already registered. Sign in instead.",
        AuthStatus.InvalidInput => "Some of the details need attention.",
        AuthStatus.SessionExpired => "Your session expired, so you were signed out. Sign in again to continue.",
        _ => "The sign-in service is unavailable right now."
    };
}
