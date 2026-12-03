namespace DoggoDex.Api.Auth;

/// <summary>
/// One issued refresh token (DOG-9): the row that makes a session renewable, and the row that makes it revocable.
/// </summary>
/// <remarks>
/// <para>
/// <b>The raw token is never stored.</b> Only its SHA-256 hash is, so a database dump — or a backup, or a log that
/// should not carry it — cannot be replayed as a session. A 256-bit random token is what makes an unsalted hash
/// enough: there is no guessable input space to brute-force, which is why no salt or keyed hash is needed here.
/// </para>
/// <para>
/// Rotation keeps the chain visible: the old row is marked <see cref="RevokedAt"/> and points at its successor
/// through <see cref="ReplacedById"/>. That gives an operator the history of a session without ever holding
/// anything that can be used to sign in.
/// </para>
/// </remarks>
public class RefreshToken
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Who the token belongs to. Cascades on user delete: no account, no sessions.</summary>
    public Guid UserId { get; set; }

    /// <summary>SHA-256 of the raw token (32 bytes). The raw value exists only in the response that issued it.</summary>
    public byte[] TokenHash { get; set; } = [];

    /// <summary>When the token was issued. Display and forensics only; expiry is enforced from <see cref="ExpiresAt"/>.</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>When the token stops being accepted, whether or not it was ever used.</summary>
    public DateTime ExpiresAt { get; set; }

    /// <summary>When the token was rotated or revoked, or null while it is still the current one.</summary>
    public DateTime? RevokedAt { get; set; }

    /// <summary>
    /// The row this one was rotated into, or null. Not a foreign key on purpose: the sweep deletes expired rows,
    /// and a self-reference would then either block the sweep or cascade through the chain; a dangling pointer on a
    /// row that can never be used again costs nothing.
    /// </summary>
    public Guid? ReplacedById { get; set; }
}
