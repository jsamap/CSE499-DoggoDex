using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using DoggoDex.Api.Auth;
using DoggoDex.Api.Infrastructure;
using DoggoDex.Shared.Auth;
using DoggoDex.Shared.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DoggoDex.Tests.Integration;

/// <summary>
/// The refresh-token contract (DOG-9): issue, rotate, revoke — and the four ways a token is refused.
/// </summary>
/// <remarks>
/// These talk to the real pipeline and a real PostgreSQL, because the thing most likely to be wrong is concurrent
/// rotation, which is a property of the database (a conditional UPDATE under a row lock) rather than of the C# in
/// front of it. Nothing here prints a token: assertions compare lengths and hashes.
/// </remarks>
[Collection(ApiCollection.Name)]
public class RefreshTokenApiTests(ApiFactory factory)
{
    private const string GenericRefusal = "That session has expired.";

    [Fact]
    public async Task Registering_IssuesAnOpaqueRefreshTokenThatOutlivesTheAccessToken()
    {
        if (!ApiFactory.HasDatabase)
        {
            return; // Requires Postgres; skipped without ConnectionStrings__DefaultConnection.
        }

        var (_, auth) = await factory.RegisterAsync();

        Assert.Equal(43, auth.RefreshToken.Length);                    // 32 random bytes, base64url
        Assert.DoesNotContain('.', auth.RefreshToken);                 // opaque, not a JWT
        Assert.True(auth.RefreshExpiresAtUtc > auth.ExpiresAtUtc);     // the session outlives one access token
        Assert.True(auth.RefreshExpiresAtUtc > DateTime.UtcNow.AddDays(6));
    }

    [Fact]
    public async Task LoggingIn_IssuesAFreshTokenEachTime()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var email = $"refresh-{Guid.NewGuid():N}@doggodex.test";
        using var client = factory.CreateClient();

        await RegisterAsync(client, email);

        using var first = await client.PostAsJsonAsync(
            "/api/auth/login", new LoginRequest { Email = email, Password = "Password1!" });
        using var second = await client.PostAsJsonAsync(
            "/api/auth/login", new LoginRequest { Email = email, Password = "Password1!" });

        var one = await first.Content.ReadFromJsonAsync<AuthResponse>();
        var two = await second.Content.ReadFromJsonAsync<AuthResponse>();

        // Two sign-ins are two sessions; neither token may be a copy of the other.
        Assert.NotEqual(one!.RefreshToken, two!.RefreshToken);
    }

    [Fact]
    public async Task Refreshing_RotatesTheToken_AndReturnsOneThatWorks()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (_, auth) = await factory.RegisterAsync();
        using var client = factory.CreateClient();

        var rotated = await RefreshAsync(client, auth.RefreshToken);

        Assert.NotNull(rotated);
        Assert.NotEqual(auth.RefreshToken, rotated!.RefreshToken);
        Assert.Equal(auth.User.Id, rotated.User.Id);
        Assert.Equal(3, rotated.Token.Split('.').Length);

        // The access token it handed back is a real one: the API accepts it on a protected endpoint.
        using var me = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        me.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", rotated.Token);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(me)).StatusCode);

        // And so is the refresh token: rotating again only works if the first rotation was recorded.
        Assert.NotNull(await RefreshAsync(client, rotated.RefreshToken));
    }

    [Fact]
    public async Task Refreshing_RefusesTheTokenItJustSpent()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (_, auth) = await factory.RegisterAsync();
        using var client = factory.CreateClient();

        await RefreshAsync(client, auth.RefreshToken);

        using var reuse = await PostAsync(client, "api/auth/refresh", auth.RefreshToken);

        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);
        Assert.Equal(GenericRefusal, (await reuse.Content.ReadFromJsonAsync<ApiProblem>())!.Title);
    }

    [Fact]
    public async Task Refreshing_RefusesARevokedToken()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (_, auth) = await factory.RegisterAsync();
        using var client = factory.CreateClient();

        await PostAsync(client, "api/auth/logout", auth.RefreshToken);

        using var response = await PostAsync(client, "api/auth/refresh", auth.RefreshToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task LoggingOut_RevokesTheLiveToken_AndIsHarmlessTwice()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (_, auth) = await factory.RegisterAsync();
        using var client = factory.CreateClient();

        using var first = await PostAsync(client, "api/auth/logout", auth.RefreshToken);
        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);

        // A retried sign-out (an impatient double click, a flaky network) must not report a failure.
        using var second = await PostAsync(client, "api/auth/logout", auth.RefreshToken);
        Assert.Equal(HttpStatusCode.NoContent, second.StatusCode);

        using var after = await PostAsync(client, "api/auth/refresh", auth.RefreshToken);
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    [Fact]
    public async Task Refreshing_RefusesAnExpiredToken()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (_, auth) = await factory.RegisterAsync();

        // A token nobody can hold any more: its row says it expired a minute ago.
        var expired = await StoreTokenAsync(auth.User.Id, DateTime.UtcNow.AddMinutes(-1));

        using var client = factory.CreateClient();
        using var response = await PostAsync(client, "api/auth/refresh", expired);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Refreshing_RefusesAnUnknownToken_WithTheSameAnswerAsARevokedOne()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (_, auth) = await factory.RegisterAsync();
        using var client = factory.CreateClient();

        await PostAsync(client, "api/auth/logout", auth.RefreshToken);

        using var revoked = await PostAsync(client, "api/auth/refresh", auth.RefreshToken);
        using var unknown = await PostAsync(client, "api/auth/refresh", RandomToken());

        // Byte for byte: an attacker cannot learn whether a token ever existed.
        Assert.Equal(HttpStatusCode.Unauthorized, revoked.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        Assert.Equal(
            await revoked.Content.ReadAsStringAsync(),
            await unknown.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Refreshing_RefusesATamperedToken()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (_, auth) = await factory.RegisterAsync();

        // One character different: a well-formed token that is simply not the one that was issued.
        var characters = auth.RefreshToken.ToCharArray();
        characters[0] = characters[0] == 'A' ? 'B' : 'A';

        using var client = factory.CreateClient();
        using var response = await PostAsync(client, "api/auth/refresh", new string(characters));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Refreshing_RefusesAMissingToken()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        using var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ConcurrentRefreshes_ProduceOneWinner_AndNeverACrashOrADuplicate()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (_, auth) = await factory.RegisterAsync();
        using var client = factory.CreateClient();

        // Six requests presenting the same token at the same moment. Rotation is a conditional UPDATE: exactly one
        // can claim the row, the rest must be refused — no 500, and no two live tokens for one rotation.
        var attempts = await Task.WhenAll(Enumerable.Range(0, 6).Select(async _ =>
        {
            using var response = await PostAsync(client, "api/auth/refresh", auth.RefreshToken);

            return (response.StatusCode, Body: await response.Content.ReadAsStringAsync());
        }));

        Assert.Single(attempts, attempt => attempt.StatusCode == HttpStatusCode.OK);
        Assert.All(
            attempts.Where(attempt => attempt.StatusCode != HttpStatusCode.OK),
            attempt => Assert.Equal(HttpStatusCode.Unauthorized, attempt.StatusCode));

        // The database agrees: one successor, and the token that was presented is spent.
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var rows = await db.RefreshTokens
            .AsNoTracking()
            .Where(token => token.UserId == auth.User.Id)
            .ToListAsync();

        var presented = Assert.Single(rows, row => row.TokenHash.SequenceEqual(RefreshTokenService.Hash(auth.RefreshToken)));
        Assert.NotNull(presented.RevokedAt);
        Assert.NotNull(presented.ReplacedById);
        Assert.Single(rows, row => row.Id == presented.ReplacedById && row.RevokedAt == null);
    }

    [Fact]
    public async Task TheRawToken_IsNeverStored()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (_, auth) = await factory.RegisterAsync();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var rows = await db.RefreshTokens
            .AsNoTracking()
            .Where(token => token.UserId == auth.User.Id)
            .ToListAsync();

        var row = Assert.Single(rows);

        // What is stored is the digest — 32 bytes — and it is the digest of exactly this token, which is how a
        // presented token is looked up. The raw value appears nowhere.
        Assert.Equal(RefreshTokenService.HashBytes, row.TokenHash.Length);
        Assert.Equal(RefreshTokenService.Hash(auth.RefreshToken), row.TokenHash);
        Assert.DoesNotContain(
            auth.RefreshToken,
            Encoding.UTF8.GetString(row.TokenHash),
            StringComparison.Ordinal);
        Assert.DoesNotContain(
            Convert.ToBase64String(row.TokenHash),
            auth.RefreshToken,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARefreshedAccessToken_KeepsTheSameIssuerAudienceAndLifetime()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (_, auth) = await factory.RegisterAsync();
        using var client = factory.CreateClient();

        var rotated = await RefreshAsync(client, auth.RefreshToken);
        var jwt = new Microsoft.IdentityModel.JsonWebTokens.JsonWebTokenHandler().ReadJsonWebToken(rotated!.Token);

        // Validation itself is unchanged (TokenAlgorithmTests covers the pin); what matters here is that a refreshed
        // token is the same *kind* of token, so nothing downstream has to special-case it.
        Assert.Equal(ApiFactory.IssuerName, jwt.Issuer);
        Assert.Contains(ApiFactory.AudienceName, jwt.Audiences);
        Assert.Equal(auth.User.Id.ToString(), jwt.Subject);

        var lifetime = jwt.ValidTo - jwt.ValidFrom;
        Assert.InRange(lifetime.TotalMinutes, 1, 60);
    }

    [Fact]
    public async Task ExpiredRows_AreSweptOnTheNextRotation()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (_, auth) = await factory.RegisterAsync();

        // A row that can never be accepted again, as if a session had lapsed months ago.
        var stale = await StoreTokenAsync(auth.User.Id, DateTime.UtcNow.AddDays(-1));

        using var client = factory.CreateClient();
        Assert.NotNull(await RefreshAsync(client, auth.RefreshToken));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.False(await db.RefreshTokens.AnyAsync(token => token.TokenHash == RefreshTokenService.Hash(stale)));
    }

    /// <summary><c>POST api/auth/refresh</c> with <paramref name="token"/>, or null when the API refused it.</summary>
    private static async Task<AuthResponse?> RefreshAsync(HttpClient client, string token)
    {
        using var response = await PostAsync(client, "api/auth/refresh", token);

        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        return await response.Content.ReadFromJsonAsync<AuthResponse>();
    }

    /// <summary>One of the two token endpoints, with the token in the body as the API expects it.</summary>
    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string url, string token) =>
        client.PostAsJsonAsync(url, new RefreshTokenRequest { RefreshToken = token });

    private static async Task RegisterAsync(HttpClient client, string email)
    {
        using var response = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest
        {
            Email = email,
            Password = "Password1!",
            Role = UserRole.Owner
        });

        response.EnsureSuccessStatusCode();
    }

    /// <summary>
    /// Writes a refresh-token row the way the service would, with an expiry the test chooses — the only way to
    /// present a token the API considers expired without waiting seven days.
    /// </summary>
    private async Task<string> StoreTokenAsync(Guid userId, DateTime expiresAt)
    {
        var raw = RandomToken();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = userId,
            TokenHash = RefreshTokenService.Hash(raw),
            CreatedAt = expiresAt.AddDays(-7),
            ExpiresAt = expiresAt
        });

        await db.SaveChangesAsync();

        return raw;
    }

    private static string RandomToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
}
