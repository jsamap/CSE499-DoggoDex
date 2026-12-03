using DoggoDex.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DoggoDex.Api.Auth;

/// <summary>
/// Counts failed sign-ins per e-mail address and locks the address after too many (DOG-9).
/// </summary>
/// <remarks>
/// <para>
/// Time comes from <see cref="TimeProvider"/> rather than <c>DateTime.UtcNow</c>, so the tests can move the clock
/// instead of sleeping for five minutes — and so a future feature that needs deterministic time has one seam to
/// use.
/// </para>
/// <para>
/// The same code path runs for addresses that have an account and addresses that do not. Nothing here reads
/// <c>Users</c>: a caller cannot tell "locked because the password was wrong five times" apart from "locked
/// because that address has never existed".
/// </para>
/// </remarks>
public sealed class LoginAttemptTracker(
    AppDbContext db,
    IOptions<LockoutOptions> options,
    TimeProvider clock)
{
    private LockoutOptions Rules => options.Value;

    /// <summary>
    /// How long <paramref name="email"/> is still locked for, or null when a sign-in attempt may proceed.
    /// An expired lock is treated as no lock.
    /// </summary>
    public async Task<TimeSpan?> LockedForAsync(string email, CancellationToken cancellationToken = default)
    {
        var attempt = await FindAsync(email, cancellationToken);

        if (attempt?.LockedUntil is not { } lockedUntil)
        {
            return null;
        }

        var remaining = lockedUntil - clock.GetUtcNow().UtcDateTime;

        return remaining > TimeSpan.Zero ? remaining : null;
    }

    /// <summary>
    /// Records one failure, locking the address at <see cref="LockoutOptions.MaxFailures"/> and starting the
    /// window over. Also clears rows that have been idle for <see cref="LockoutOptions.StaleAfterHours"/>.
    /// </summary>
    public async Task RegisterFailureAsync(string email, CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var attempt = await FindAsync(email, cancellationToken);

        if (attempt is null)
        {
            attempt = new LoginAttempt { Email = email, UpdatedAt = now };
            db.LoginAttempts.Add(attempt);
        }

        attempt.Failures++;
        attempt.UpdatedAt = now;

        if (attempt.Failures >= Math.Max(1, Rules.MaxFailures))
        {
            attempt.LockedUntil = now.AddMinutes(Math.Max(1, Rules.Minutes));
        }

        await CleanupAsync(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Forgets the failures for <paramref name="email"/>: a successful sign-in proves the owner is present.</summary>
    public async Task ClearAsync(string email, CancellationToken cancellationToken = default)
    {
        var attempt = await FindAsync(email, cancellationToken);

        if (attempt is null)
        {
            return;
        }

        db.LoginAttempts.Remove(attempt);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Deletes rows nothing has touched for a day. Opportunistic — run on every failure rather than on a timer,
    /// because a background job for a few hundred rows would cost more than it saves. Callers save the context.
    /// </summary>
    private async Task CleanupAsync(CancellationToken cancellationToken)
    {
        var cutoff = clock.GetUtcNow().UtcDateTime.AddHours(-Math.Max(1, Rules.StaleAfterHours));

        await db.LoginAttempts
            .Where(attempt => attempt.UpdatedAt < cutoff)
            .ExecuteDeleteAsync(cancellationToken);
    }

    private Task<LoginAttempt?> FindAsync(string email, CancellationToken cancellationToken) =>
        db.LoginAttempts.FirstOrDefaultAsync(attempt => attempt.Email == email, cancellationToken);
}
