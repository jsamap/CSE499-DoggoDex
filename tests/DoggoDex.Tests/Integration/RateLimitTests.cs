using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using DoggoDex.Shared.Auth;
using DoggoDex.Shared.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

namespace DoggoDex.Tests.Integration;

/// <summary>
/// The rate limiter (RateLimiting/RateLimitingExtensions.cs). Each test builds its own host through
/// <see cref="Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory{TEntryPoint}.WithWebHostBuilder"/> with
/// tiny windows, because the shared <see cref="ApiFactory"/> deliberately runs with the limits raised —
/// otherwise the rest of the suite, which registers a user per test from one address, would throttle itself.
/// </summary>
[Collection(ApiCollection.Name)]
public class RateLimitTests(ApiFactory factory)
{
    [Fact]
    public async Task Login_AllowsTheBudget_ThenAnswers429AsAProblem()
    {
        if (!ApiFactory.HasDatabase)
        {
            return; // Requires Postgres; skipped without ConnectionStrings__DefaultConnection.
        }

        using var limited = WithLimits(authPermit: 2);

        using var client = limited.CreateClient();

        // A fresh address every run: since lockout (DOG-9) failures are counted in the database, so a fixed address
        // would carry two failures into the next run and spend them here — the first attempt below would then be
        // answered 429 by the lockout rather than 401 by this test's subject, the rate limiter.
        var body = new { Email = $"throttled-{Guid.NewGuid():N}@doggodex.test", Password = "Password1!" };

        // Two attempts fit in the budget: both are answered on their merits (401, wrong credentials).
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            using var allowed = await client.PostAsJsonAsync("/api/auth/login", body);
            Assert.Equal(HttpStatusCode.Unauthorized, allowed.StatusCode);
        }

        using var throttled = await client.PostAsJsonAsync("/api/auth/login", body);

        Assert.Equal(HttpStatusCode.TooManyRequests, throttled.StatusCode);
        Assert.Equal("application/problem+json", throttled.Content.Headers.ContentType?.MediaType);
        Assert.NotNull(throttled.Headers.RetryAfter);

        var problem = await throttled.Content.ReadFromJsonAsync<ProblemBody>();
        Assert.NotNull(problem);
        Assert.Equal(429, problem!.Status);
        Assert.Equal("Too many requests.", problem.Title);
        Assert.False(string.IsNullOrWhiteSpace(problem.Detail));
    }

    [Fact]
    public async Task Register_SharesTheSameCredentialBudget()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        using var limited = WithLimits(authPermit: 1);
        using var client = limited.CreateClient();

        using var first = await client.PostAsJsonAsync("/api/auth/register", NewRegistration());
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        using var second = await client.PostAsJsonAsync("/api/auth/register", NewRegistration());

        Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);
    }

    [Fact]
    public async Task TheGeneralLimit_CoversAnonymousEndpoints()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        using var limited = WithLimits(globalPermit: 2);
        using var client = limited.CreateClient();

        for (var attempt = 1; attempt <= 2; attempt++)
        {
            using var allowed = await client.GetAsync("/api/dogs");
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }

        using var throttled = await client.GetAsync("/api/dogs");

        Assert.Equal(HttpStatusCode.TooManyRequests, throttled.StatusCode);
    }

    [Fact]
    public async Task TheHealthEndpoint_IsNeverThrottled()
    {
        // A platform health check is not a client: throttling it turns a busy minute into a restart.
        using var limited = WithLimits(globalPermit: 1);
        using var client = limited.CreateClient();

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            using var response = await client.GetAsync("/health");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    [Fact]
    public async Task AnAuthenticatedCall_IsAlsoCountedAgainstTheGeneralLimit()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        using var limited = WithLimits(globalPermit: 1);
        using var setup = limited.CreateClient();

        using var register = await setup.PostAsJsonAsync("/api/auth/register", NewRegistration(UserRole.Owner));
        register.EnsureSuccessStatusCode();

        var auth = await register.Content.ReadFromJsonAsync<AuthResponse>();
        using var client = limited.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.Token);

        // The register above spent the whole budget (one request); the next call is refused whatever it is.
        using var response = await client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
    }

    [Fact]
    public async Task Refreshing_HasItsOwnBudget_SeparateFromTheCredentialOne()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        // One refresh a minute, credentials wide open: the two budgets must not be one bucket, or a shared address
        // renewing a session would spend the sign-in budget (and vice versa).
        using var limited = WithLimits(refreshPermit: 1);
        using var client = limited.CreateClient();

        using var first = await PostRefreshAsync(client);
        Assert.Equal(HttpStatusCode.Unauthorized, first.StatusCode);   // refused on its merits, not throttled

        using var throttled = await PostRefreshAsync(client);
        Assert.Equal(HttpStatusCode.TooManyRequests, throttled.StatusCode);
    }

    private static Task<HttpResponseMessage> PostRefreshAsync(HttpClient client) =>
        client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = "not-a-real-token" });

    private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> WithLimits(
        int authPermit = 100000,
        int globalPermit = 100000,
        int refreshPermit = 100000) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration(
            (_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RateLimiting:Auth:PermitLimit"] = authPermit.ToString(),
                ["RateLimiting:Auth:WindowSeconds"] = "60",
                ["RateLimiting:Refresh:PermitLimit"] = refreshPermit.ToString(),
                ["RateLimiting:Refresh:WindowSeconds"] = "60",
                ["RateLimiting:Global:PermitLimit"] = globalPermit.ToString(),
                ["RateLimiting:Global:WindowSeconds"] = "60"
            })));

    private static RegisterRequest NewRegistration(UserRole role = UserRole.Community) => new()
    {
        Email = $"rate-limit-{Guid.NewGuid():N}@doggodex.test",
        Password = "Password1!",
        Role = role
    };

    /// <summary>The subset of RFC 7807 this suite reads back.</summary>
    private sealed class ProblemBody
    {
        public int Status { get; set; }
        public string? Title { get; set; }
        public string? Detail { get; set; }
    }
}
