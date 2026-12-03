using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using DoggoDex.Shared.Auth;
using DoggoDex.Shared.Models;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace DoggoDex.Tests.Integration;

/// <summary>
/// The algorithm pin in Auth/AuthServiceCollectionExtensions.cs. A token is only accepted when it says HS256
/// *and* verifies; a token signed with the right key under a different HMAC (or with no signature at all) is
/// rejected with 401 rather than trusted because the signature happens to validate.
/// </summary>
[Collection(ApiCollection.Name)]
public class TokenAlgorithmTests(ApiFactory factory)
{
    [Fact]
    public async Task AnHs256Token_IsAccepted()
    {
        if (!ApiFactory.HasDatabase)
        {
            return; // Requires Postgres; skipped without ConnectionStrings__DefaultConnection.
        }

        var (client, user) = await RegisteredOwnerAsync();

        // The control for the two tests below: same claims, same key, the one algorithm the app uses.
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer", Token(user.Id, SecurityAlgorithms.HmacSha256));

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task AnHs512Token_SignedWithTheSameKey_IsRejected()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (client, user) = await RegisteredOwnerAsync();

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer", Token(user.Id, SecurityAlgorithms.HmacSha512));

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AnUnsignedToken_IsRejected()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (client, user) = await RegisteredOwnerAsync();

        // alg: none with a signature-shaped tail: the classic "strip the signature" attempt.
        var header = Base64Url(Encoding.UTF8.GetBytes("""{"alg":"none","typ":"JWT"}"""));
        var payload = Base64Url(Encoding.UTF8.GetBytes($$"""
            {"sub":"{{user.Id}}","role":"Owner","iss":"{{ApiFactory.IssuerName}}","aud":"{{ApiFactory.AudienceName}}"}
            """.ReplaceLineEndings(string.Empty)));

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", $"{header}.{payload}.");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ATokenSignedWithAnotherKey_IsRejected()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (client, user) = await RegisteredOwnerAsync();

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer", Token(user.Id, SecurityAlgorithms.HmacSha256, new string('z', 40)));

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private async Task<(HttpClient Client, UserInfo User)> RegisteredOwnerAsync()
    {
        var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest
        {
            Email = $"algorithm-{Guid.NewGuid():N}@doggodex.test",
            Password = "Password1!",
            Role = UserRole.Owner
        });
        response.EnsureSuccessStatusCode();

        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        return (client, auth!.User);
    }

    private static string Token(Guid userId, string algorithm, string? key = null)
    {
        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new System.Security.Claims.ClaimsIdentity(
            [
                new System.Security.Claims.Claim("sub", userId.ToString()),
                new System.Security.Claims.Claim("email", "algorithm@doggodex.test"),
                new System.Security.Claims.Claim("role", nameof(UserRole.Owner))
            ]),
            Issuer = ApiFactory.IssuerName,
            Audience = ApiFactory.AudienceName,
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key ?? ApiFactory.SigningKey)),
                algorithm)
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
