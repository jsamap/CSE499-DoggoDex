using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace DoggoDex.Api.RateLimiting;

/// <summary>
/// Request throttling for the public API: a strict per-IP limit on the credential endpoints (the ones worth
/// guessing at) and a looser one everywhere else.
/// </summary>
/// <remarks>
/// <para>
/// Keyed on the client's address, which is only meaningful because <c>UseForwardedHeaders</c> runs first:
/// behind Render every request arrives from the proxy, so without that middleware the partition key would be
/// the proxy for everybody and one visitor could exhaust the budget for all of them.
/// </para>
/// <para>
/// The limits are configuration (<c>RateLimiting:*</c>), not constants, because a load test and a probe of
/// the deployed app want different numbers. Both windows are fixed: a sliding window buys smoothness this
/// app does not need, and fixed windows keep the arithmetic explainable in <c>docs/SECURITY.md</c>.
/// </para>
/// </remarks>
public static class RateLimitingExtensions
{
    /// <summary>The policy name <see cref="Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute"/> uses.</summary>
    public const string AuthPolicy = "auth";

    /// <summary>
    /// The policy for photo uploads (DOG-15): stricter than the shared budget because each accepted upload writes
    /// up to 2 MB into the database, and looser than <see cref="AuthPolicy"/> because choosing a photo and having
    /// it rejected once or twice is normal use, not an attack.
    /// </summary>
    public const string UploadPolicy = "uploads";

    /// <summary>
    /// The policy for the refresh/logout endpoints (DOG-9). Looser than <see cref="AuthPolicy"/> on purpose: these
    /// are not guessable — the token is 256 random bits — and a shared campus address with several browsers
    /// renewing a session is ordinary traffic, not an attack. A budget of five would sign people out.
    /// </summary>
    public const string RefreshPolicy = "refresh";

    /// <summary>Where the limits live, so the docs and the JSON cannot drift apart.</summary>
    public const string SectionName = "RateLimiting";

    /// <summary>Adds the limiter plus the fixed-window budgets for the credential endpoints and everything else.</summary>
    /// <remarks>
    /// The numbers are read from the request's own <see cref="IConfiguration"/> when a partition is first
    /// created rather than once at registration. That keeps the limiter configured by whatever the host
    /// actually resolved — including a source added after the container was built, which is how the tests
    /// point a single host at a two-request window — and it means a limit change needs a restart only for
    /// partitions that already exist.
    /// </remarks>
    public static IServiceCollection AddDoggoDexRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            // The default is 503; a throttled client needs 429 and a Retry-After it can obey.
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.AddPolicy(AuthPolicy, Partition($"{SectionName}:Auth", permitLimit: 5, windowSeconds: 60));

            // Ten uploads a minute per address: enough for "that one was too big, that one was a WebP, here is the
            // right file", and few enough that a script cannot stream gigabytes into a 1 GB database.
            options.AddPolicy(UploadPolicy, Partition($"{SectionName}:Uploads", permitLimit: 10, windowSeconds: 60));

            // Renewing a session: 30 a minute per address. Two browsers behind one campus NAT, each refreshing on
            // an expired access token, must not be throttled into a sign-out — and there is nothing to guess here.
            options.AddPolicy(RefreshPolicy, Partition($"{SectionName}:Refresh", permitLimit: 30, windowSeconds: 60));

            // Everything else — including the endpoints that are anonymous on purpose — shares one budget
            // per address. /health is exempt: a platform health check is not a client, and throttling it
            // would turn a busy minute into a restart.
            var global = Partition($"{SectionName}:Global", permitLimit: 120, windowSeconds: 60);

            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
                http.Request.Path.StartsWithSegments("/health")
                    ? RateLimitPartition.GetNoLimiter("health")
                    : global(http));

            options.OnRejected = async (context, cancellationToken) =>
            {
                var response = context.HttpContext.Response;

                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    response.Headers.RetryAfter =
                        Math.Ceiling(retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
                }

                // ProblemDetails rather than an empty body: the web app and any other consumer already read
                // errors in that shape, and "you are being throttled" is a status a client can act on.
                await response.WriteAsJsonAsync(
                    new ProblemDetails
                    {
                        Status = StatusCodes.Status429TooManyRequests,
                        Title = "Too many requests.",
                        Detail = "Too many requests from this address. Wait for the window to reset and try again."
                    },
                    options: null,
                    contentType: "application/problem+json",
                    cancellationToken: cancellationToken);
            };
        });

        return services;
    }

    private static FixedWindowRateLimiterOptions Window(RateLimitWindow window) => new()
    {
        PermitLimit = window.PermitLimit,
        Window = TimeSpan.FromSeconds(window.WindowSeconds),
        QueueLimit = 0
    };

    /// <summary>
    /// One partitioned fixed window, configured from the section named by <paramref name="section"/>. The
    /// partitioner delegate runs per request but the limiter it describes is created once per key.
    /// </summary>
    private static Func<HttpContext, RateLimitPartition<string>> Partition(
        string section,
        int permitLimit,
        int windowSeconds) =>
        http =>
        {
            var configuration = http.RequestServices.GetService<IConfiguration>();
            var window = configuration is null
                ? new RateLimitWindow(permitLimit, windowSeconds)
                : RateLimitWindow.From(configuration, section, permitLimit, windowSeconds);

            return RateLimitPartition.GetFixedWindowLimiter(ClientKey(http), _ => Window(window));
        };

    /// <summary>
    /// The partition key. A missing address (a test host, an in-process call) is its own bucket rather than
    /// an exception: the limiter must never be the reason a request fails.
    /// </summary>
    private static string ClientKey(HttpContext http) =>
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    /// <summary>One window's numbers, read from configuration with a default that is safe to ship.</summary>
    private sealed record RateLimitWindow(int PermitLimit, int WindowSeconds)
    {
        public static RateLimitWindow From(IConfiguration configuration, string section, int permitLimit, int windowSeconds) =>
            new(
                Math.Max(1, configuration.GetValue($"{section}:PermitLimit", permitLimit)),
                Math.Max(1, configuration.GetValue($"{section}:WindowSeconds", windowSeconds)));
    }
}
