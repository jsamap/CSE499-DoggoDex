namespace DoggoDex.Api.Auth;

/// <summary>
/// Consecutive failed sign-ins for one e-mail address (DOG-9). A row exists for any address that has been tried,
/// <b>including addresses with no account</b>: that is what makes a locked-out unknown address answer exactly like
/// a locked-out real one, so the endpoint cannot be used to find out which addresses are registered.
/// </summary>
/// <remarks>
/// Keyed by the normalised e-mail (trimmed, lower-case) rather than by <c>UserId</c> on purpose — a column on
/// <c>User</c> could only count failures for accounts that exist, and an unknown address would then always answer
/// "invalid email or password" instead of "too many attempts".
/// </remarks>
public class LoginAttempt
{
    /// <summary>The normalised e-mail address. Primary key: one row per address, no second row to fall out of step.</summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>Consecutive failures since the last success (or since the last lock expired).</summary>
    public int Failures { get; set; }

    /// <summary>When the lock ends, or null while the address is not locked.</summary>
    public DateTime? LockedUntil { get; set; }

    /// <summary>Last touch, used to clear rows that have gone quiet.</summary>
    public DateTime UpdatedAt { get; set; }
}
