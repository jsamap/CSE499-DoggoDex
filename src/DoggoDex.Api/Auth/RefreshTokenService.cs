using System.Security.Cryptography;
using System.Text;
using DoggoDex.Api.Infrastructure;
using DoggoDex.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DoggoDex.Api.Auth;

/// <summary>
/// Issues, rotates and revokes refresh tokens (DOG-9).
/// </summary>
/// <remarks>
/// <para>
/// A refresh token is 256 bits from <see cref="RandomNumberGenerator"/> encoded as base64url — opaque, so there is
/// nothing inside it to read or to forge, and only its SHA-256 hash is ever written down.
/// </para>
/// <para>
/// <b>Rotation is a compare-and-set.</b> Two requests presenting the same token must not both walk away with a new
/// session, so the old row is revoked with a single conditional <c>UPDATE … WHERE RevokedAt IS NULL</c> inside a
/// transaction. PostgreSQL takes a row lock, the second statement re-evaluates its predicate after the first
/// commits, matches nothing, and that caller is refused. No duplicate token, no exception, no lost update.
/// </para>
/// <para>
/// <b>A reused token is refused, but its family is not.</b> See <c>docs/SECURITY.md</c> for why that trade-off was
/// taken: a replayed token buys an attacker nothing, while revoking the whole family would let anyone holding an
/// old copy end somebody else's session.
/// </para>
/// </remarks>
public interface IRefreshTokenService
{
    /// <summary>Issues a fresh token for <paramref name="user"/> and returns it with its raw value.</summary>
    Task<IssuedRefreshToken> IssueAsync(User user, CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates and rotates <paramref name="rawToken"/>. Null when the token is unknown, expired, revoked or
    /// already rotated — the caller answers all four the same way.
    /// </summary>
    Task<RotatedRefreshToken?> RotateAsync(string rawToken, CancellationToken cancellationToken = default);

    /// <summary>Revokes <paramref name="rawToken"/> if it is still current. Idempotent by design.</summary>
    Task RevokeAsync(string rawToken, CancellationToken cancellationToken = default);
}

/// <summary>A newly issued token: the raw value (for the response only) and when it stops being accepted.</summary>
public sealed record IssuedRefreshToken(string Token, DateTime ExpiresAtUtc);

/// <summary>The result of a rotation: the user it belongs to, and the token that replaces the one presented.</summary>
public sealed record RotatedRefreshToken(User User, IssuedRefreshToken Token);

public sealed class RefreshTokenService(
    AppDbContext db,
    IOptions<JwtOptions> options,
    TimeProvider clock) : IRefreshTokenService
{
    /// <summary>32 bytes = 256 bits of entropy, which is what the hash does not have to make up for.</summary>
    private const int TokenBytes = 32;

    /// <summary>A SHA-256 digest is always 32 bytes; a stored hash of any other length is a bug, not a token.</summary>
    public const int HashBytes = 32;

    private TimeSpan Lifetime => TimeSpan.FromDays(Math.Max(1, options.Value.RefreshDays));

    public async Task<IssuedRefreshToken> IssueAsync(User user, CancellationToken cancellationToken = default)
    {
        var (row, issued) = NewToken(user.Id, clock.GetUtcNow().UtcDateTime);

        db.RefreshTokens.Add(row);

        // Opportunistic, like the lockout tracker's sweep: a timer for a few hundred rows costs more than it
        // saves, and every sign-in and every rotation is already a write.
        await CleanupAsync(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        return issued;
    }

    public async Task<RotatedRefreshToken?> RotateAsync(string rawToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rawToken))
        {
            return null;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var hash = Hash(rawToken);

        // AsNoTracking: the claim below goes through ExecuteUpdate, so a tracked copy would only go stale.
        var current = await db.RefreshTokens
            .AsNoTracking()
            .FirstOrDefaultAsync(token => token.TokenHash == hash, cancellationToken);

        if (current is null || current.RevokedAt is not null || current.ExpiresAt <= now)
        {
            return null;
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == current.UserId, cancellationToken);

        if (user is null)
        {
            // The account is gone and its tokens cascaded with it; this is only reachable through a stale read.
            return null;
        }

        var (row, issued) = NewToken(user.Id, now);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // The whole point: one statement that both revokes and links, and that only succeeds for one caller.
        var claimed = await db.RefreshTokens
            .Where(token => token.Id == current.Id && token.RevokedAt == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(token => token.RevokedAt, now)
                    .SetProperty(token => token.ReplacedById, row.Id),
                cancellationToken);

        if (claimed == 0)
        {
            // Another request rotated this token first. Its successor is the live one; this one is spent.
            await transaction.RollbackAsync(cancellationToken);
            return null;
        }

        db.RefreshTokens.Add(row);
        await CleanupAsync(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return new RotatedRefreshToken(user, issued);
    }

    public async Task RevokeAsync(string rawToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rawToken))
        {
            return;
        }

        var hash = Hash(rawToken);
        var now = clock.GetUtcNow().UtcDateTime;

        // The same conditional shape as the rotation: revoking twice is a no-op rather than an error, and revoking
        // something that was already rotated must not overwrite the ReplacedById link.
        await db.RefreshTokens
            .Where(token => token.TokenHash == hash && token.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.RevokedAt, now), cancellationToken);
    }

    /// <summary>
    /// Builds a token and its row without touching the database, so a rotation can know the successor's id before
    /// the conditional update that links to it.
    /// </summary>
    private (RefreshToken Row, IssuedRefreshToken Issued) NewToken(Guid userId, DateTime now)
    {
        var raw = Base64Url(RandomNumberGenerator.GetBytes(TokenBytes));
        var expires = now.Add(Lifetime);

        var row = new RefreshToken
        {
            UserId = userId,
            TokenHash = Hash(raw),
            CreatedAt = now,
            ExpiresAt = expires
        };

        return (row, new IssuedRefreshToken(raw, expires));
    }

    /// <summary>
    /// Deletes rows that can never be accepted again. Validation checks the expiry before anything else, so an
    /// expired row is unreachable; keeping it would only grow the table.
    /// </summary>
    private async Task CleanupAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;

        await db.RefreshTokens
            .Where(token => token.ExpiresAt < now)
            .ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>SHA-256 of the raw token, UTF-8 encoded. This is the only form that is ever stored.</summary>
    public static byte[] Hash(string rawToken) => SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));

    /// <summary>base64url without padding: safe in JSON, a form field and a cookie, and 43 characters long.</summary>
    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
