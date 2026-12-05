using System.ComponentModel.DataAnnotations;
using DoggoDex.Shared.Models;

namespace DoggoDex.Shared.Auth;

public class RegisterRequest
{
    [Required, EmailAddress, MaxLength(256)]
    public string Email { get; set; } = "";

    [Required, MinLength(8), MaxLength(100)]
    [RegularExpression(@"^(?=.*[a-z])(?=.*\d).{8,100}$",
        ErrorMessage = "Password must be 8-100 characters and contain a lowercase letter and a digit.")]
    public string Password { get; set; } = "";

    /// <summary>Owner, Establishment or Community. Admin cannot be self-assigned.</summary>
    [Required]
    public UserRole Role { get; set; }
}

public class LoginRequest
{
    [Required, EmailAddress]
    public string Email { get; set; } = "";

    [Required]
    public string Password { get; set; } = "";
}

public class AuthResponse
{
    public string Token { get; set; } = "";
    public DateTime ExpiresAtUtc { get; set; }
    public UserInfo User { get; set; } = new();

    /// <summary>
    /// The opaque refresh token (DOG-9), or an empty string for a caller that has none. Additive on purpose: a
    /// client written before refresh existed reads <see cref="Token"/> and ignores this.
    /// </summary>
    /// <remarks>
    /// Deliberately <b>not</b> a JWT: it carries no claims, so there is nothing in it to read, tamper with or
    /// trust beyond "the API can find its hash". It only ever travels in a request body, never in a URL.
    /// </remarks>
    public string RefreshToken { get; set; } = "";

    /// <summary>
    /// When <see cref="RefreshToken"/> stops being accepted. The web cookie lives exactly this long, so a session
    /// lasts as long as it can actually be renewed rather than as long as one access token.
    /// </summary>
    public DateTime RefreshExpiresAtUtc { get; set; }
}

/// <summary>
/// The body of <c>POST api/auth/refresh</c> and <c>POST api/auth/logout</c>: the opaque token to rotate or revoke.
/// Both endpoints take the same shape, so the web app has one thing to send.
/// </summary>
public class RefreshTokenRequest
{
    /// <summary>The raw token as issued. Unknown, expired and revoked tokens are all answered the same way.</summary>
    [Required]
    public string RefreshToken { get; set; } = "";
}

public class UserInfo
{
    public Guid Id { get; set; }
    public string Email { get; set; } = "";
    public UserRole Role { get; set; }
}
