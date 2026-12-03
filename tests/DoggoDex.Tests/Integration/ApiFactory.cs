using System.Net.Http.Headers;
using System.Net.Http.Json;
using DoggoDex.Shared.Auth;
using DoggoDex.Shared.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace DoggoDex.Tests.Integration;

/// <summary>
/// Boots the real API pipeline (migrations + seeder included) against the Postgres
/// instance referenced by ConnectionStrings__DefaultConnection, the same variable the
/// CI workflow exports. Integration tests no-op when that variable is absent.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public const string ConnectionStringVariable = "ConnectionStrings__DefaultConnection";

    /// <summary>
    /// The key this factory gives the API. Public because the algorithm tests sign their own tokens with it:
    /// the point of those tests is that a *valid* signature with the *wrong* algorithm is still refused.
    /// </summary>
    public const string SigningKey = "integration-test-signing-key-abcdefghijklmnopqrstuvwxyz0123456789";

    public const string IssuerName = "doggodex-api";
    public const string AudienceName = "doggodex-web";


    static ApiFactory()
    {
        // Program.cs reads configuration before the host is built, so these have to be real
        // environment variables rather than deferred in-memory providers.
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("Jwt__Key")))
        {
            Environment.SetEnvironmentVariable("Jwt__Key", SigningKey);
        }

        // The credential endpoints are rate limited per IP (RateLimiting/RateLimitingExtensions.cs) and the
        // test host has no address, so every request shares one bucket. Left at the shipped 5/minute the
        // suite would throttle itself; the limiter's own behaviour is covered by RateLimitTests, which
        // builds a host with small limits instead of making this one unusable.
        Environment.SetEnvironmentVariable("RateLimiting__Auth__PermitLimit", "100000");
        Environment.SetEnvironmentVariable("RateLimiting__Global__PermitLimit", "100000");

        // Photo uploads have their own, tighter budget (RateLimiting:Uploads, 10/minute). The per-account cap
        // test alone uploads eleven files and the rest a few more, all from the single address this host has.
        Environment.SetEnvironmentVariable("RateLimiting__Uploads__PermitLimit", "100000");

        // Session renewal (RateLimiting:Refresh, 30/minute) is exercised repeatedly by the refresh-token tests,
        // which rotate several times each — all from the one address this host has.
        Environment.SetEnvironmentVariable("RateLimiting__Refresh__PermitLimit", "100000");
    }

    /// <summary>True when a test database is configured; otherwise integration tests no-op.</summary>
    public static bool HasDatabase =>
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionStringVariable));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
    }

    public async Task<HttpClient> CreateAuthenticatedClientAsync(UserRole role = UserRole.Owner) =>
        (await RegisterAsync(role)).Client;

    /// <summary>
    /// Registers a throwaway account of <paramref name="role"/>, attaches its token, and hands both back: a
    /// test that needs the account's id (to own a second profile, or to prove a token is that user's) should
    /// not have to call <c>/api/auth/me</c> to find out.
    /// </summary>
    public async Task<(HttpClient Client, AuthResponse Auth)> RegisterAsync(UserRole role = UserRole.Owner)
    {
        var client = CreateClient();
        var email = $"api-tests-{Guid.NewGuid():N}@doggodex.test";

        using var response = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest
        {
            Email = email,
            Password = "Password1!",
            Role = role
        });
        response.EnsureSuccessStatusCode();

        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", auth!.Token);

        return (client, auth);
    }
}

/// <summary>The parts of RFC 7807 this suite reads back, including the validation shape.</summary>
public sealed class ApiProblem
{
    public int? Status { get; set; }
    public string? Title { get; set; }
    public string? Detail { get; set; }
    public Dictionary<string, string[]>? Errors { get; set; }
}


[CollectionDefinition(ApiCollection.Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api-integration";
}
