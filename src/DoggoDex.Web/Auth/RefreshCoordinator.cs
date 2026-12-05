using System.Security.Cryptography;
using System.Text;
using DoggoDex.Web.Api;

namespace DoggoDex.Web.Auth;

/// <summary>
/// Makes sure one session is refreshed once (DOG-9), however many requests need it at the same moment.
/// </summary>
/// <remarks>
/// <para>
/// A page load is several requests: the document, its assets, and whatever the page fetches as it renders. If the
/// access token has expired, every one of them would otherwise call <c>POST api/auth/refresh</c> with the same
/// refresh token — and because rotation revokes it, the winner would succeed and <b>every loser would be refused</b>,
/// signing the visitor out in the middle of a page that worked.
/// </para>
/// <para>
/// So a refresh is keyed by the token being rotated and shared: the first caller starts it, the others await the
/// same task. Completed outcomes stay available for <see cref="ReuseWindow"/> because a response's
/// <c>Set-Cookie</c> takes a moment to reach the browser — a request that left before it landed still carries the
/// old token, and it needs the same answer rather than a <c>401</c>.
/// </para>
/// <para>
/// The call runs in <b>its own scope</b>, deliberately: the task is shared, so tying it to the scope of whichever
/// request happened to arrive first would let that request's completion dispose the client the others await.
/// </para>
/// </remarks>
public sealed class RefreshCoordinator
{
    /// <summary>How long a completed refresh is reused for requests that were already in flight.</summary>
    public static readonly TimeSpan ReuseWindow = TimeSpan.FromSeconds(30);

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Task<AuthOutcome>> _running = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (AuthOutcome Outcome, DateTimeOffset At)> _completed = new(StringComparer.Ordinal);
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<RefreshCoordinator> _logger;

    public RefreshCoordinator(IServiceScopeFactory scopes, ILogger<RefreshCoordinator> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    /// <summary>
    /// The outcome of renewing <paramref name="refreshToken"/>, running at most one call for it at a time. Never
    /// throws: a failure is an <see cref="AuthStatus.Unavailable"/> outcome the caller turns into a sign-out.
    /// </summary>
    public Task<AuthOutcome> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return Task.FromResult(new AuthOutcome(AuthStatus.SessionExpired));
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromResult(new AuthOutcome(AuthStatus.Unavailable));
        }

        var key = Key(refreshToken);

        lock (_gate)
        {
            Sweep();

            if (_completed.TryGetValue(key, out var completed))
            {
                return Task.FromResult(completed.Outcome);
            }

            if (_running.TryGetValue(key, out var running))
            {
                return running;
            }

            var started = RefreshInOwnScopeAsync(refreshToken);
            _running[key] = started;

            // Cleaned up by continuation rather than inside the task: the task can finish before it is stored above,
            // and only the task that is still the current one for this key may be removed.
            _ = started.ContinueWith(
                finished => Forget(key, finished),
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);

            return started;
        }
    }

    private async Task<AuthOutcome> RefreshInOwnScopeAsync(string refreshToken)
    {
        try
        {
            using var scope = _scopes.CreateScope();
            var auth = scope.ServiceProvider.GetRequiredService<IAuthApi>();

            // No request token on purpose: one visitor closing a tab must not cancel the renewal that the other
            // requests for this session are awaiting. The client's own timeout still bounds it.
            return await auth.RefreshAsync(refreshToken, CancellationToken.None);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            // No token in this message, and none in the exception: only the fact that the call did not complete.
            _logger.LogWarning(exception, "The session could not be renewed: the API did not answer.");
            return new AuthOutcome(AuthStatus.Unavailable);
        }
    }

    private void Forget(string key, Task<AuthOutcome> finished)
    {
        lock (_gate)
        {
            if (_running.TryGetValue(key, out var current) && ReferenceEquals(current, finished))
            {
                _running.Remove(key);
            }

            if (finished.Status == TaskStatus.RanToCompletion && finished.Result.IsSuccess)
            {
                _completed[key] = (finished.Result, DateTimeOffset.UtcNow);
            }
        }
    }

    /// <summary>
    /// Drops reuse entries older than the window. Called under the lock, on the refresh path only, so it cannot grow
    /// without bound and costs nothing on requests that never refresh.
    /// </summary>
    private void Sweep()
    {
        if (_completed.Count == 0)
        {
            return;
        }

        var cutoff = DateTimeOffset.UtcNow - ReuseWindow;

        foreach (var key in _completed.Where(entry => entry.Value.At < cutoff).Select(entry => entry.Key).ToList())
        {
            _completed.Remove(key);
        }
    }

    /// <summary>
    /// The dictionary key: SHA-256 of the token, so the raw value is not held as a long-lived key in memory. Two
    /// different sessions never collide, and the same session always lands on the same entry.
    /// </summary>
    private static string Key(string refreshToken) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken)));
}
