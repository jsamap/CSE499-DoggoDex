using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using DoggoDex.Shared.Auth;
using DoggoDex.Shared.Models;

namespace DoggoDex.Tests.Integration;

/// <summary>
/// The account endpoints: who may register, what a weak password or a duplicate email gets, and that signing
/// in does not tell an attacker which addresses exist. The cookie the web app writes on top of this is
/// covered by the web tests; this is the API's own contract.
/// </summary>
[Collection(ApiCollection.Name)]
public class AuthApiTests(ApiFactory factory)
{
    [Theory]
    [InlineData(UserRole.Owner)]
    [InlineData(UserRole.Establishment)]
    [InlineData(UserRole.Community)]
    public async Task Register_AcceptsEverySelfServiceRole_AndTheTokenWorks(UserRole role)
    {
        if (!ApiFactory.HasDatabase)
        {
            return; // Requires Postgres; skipped without ConnectionStrings__DefaultConnection.
        }

        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest
        {
            Email = $"auth-{Guid.NewGuid():N}@doggodex.test",
            Password = "Password1!",
            Role = role
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(auth);
        Assert.Equal(role, auth!.User.Role);
        Assert.Equal(3, auth.Token.Split('.').Length);          // a JWT, not an opaque blob
        Assert.True(auth.ExpiresAtUtc > DateTime.UtcNow);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        var me = await client.GetFromJsonAsync<UserInfo>("/api/auth/me");

        Assert.Equal(auth.User.Id, me!.Id);
        Assert.Equal(role, me.Role);
    }

    [Fact]
    public async Task Register_RefusesTheAdminRole()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest
        {
            Email = $"auth-{Guid.NewGuid():N}@doggodex.test",
            Password = "Password1!",
            Role = UserRole.Admin
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Admin", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Register_RefusesADuplicateEmail_WhateverItsCase()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        using var client = factory.CreateClient();
        var email = $"auth-{Guid.NewGuid():N}@doggodex.test";

        using var first = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest
        {
            Email = email,
            Password = "Password1!",
            Role = UserRole.Owner
        });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        // The API lowercases before comparing, so a shouty duplicate is the same account.
        using var second = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest
        {
            Email = email.ToUpperInvariant(),
            Password = "Password1!",
            Role = UserRole.Owner
        });

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal(
            "That email is already registered.",
            (await second.Content.ReadFromJsonAsync<ApiProblem>())!.Title);
    }

    [Theory]
    [InlineData("password")]     // no digit
    [InlineData("12345678")]     // no lowercase letter
    [InlineData("Pass1")]        // too short
    public async Task Register_RefusesAWeakPassword(string password)
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest
        {
            Email = $"auth-{Guid.NewGuid():N}@doggodex.test",
            Password = password,
            Role = UserRole.Owner
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var problem = await response.Content.ReadFromJsonAsync<ApiProblem>();
        Assert.NotNull(problem?.Errors);
        Assert.Contains("Password", problem!.Errors!.Keys);
    }

    [Fact]
    public async Task Register_RefusesAMalformedEmail()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest
        {
            Email = "not-an-address",
            Password = "Password1!",
            Role = UserRole.Owner
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Login_Succeeds_ForTheRightPassword()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var email = $"auth-{Guid.NewGuid():N}@doggodex.test";
        using var client = factory.CreateClient();

        using var registered = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest
        {
            Email = email,
            Password = "Password1!",
            Role = UserRole.Community
        });
        Assert.Equal(HttpStatusCode.OK, registered.StatusCode);

        using var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Email = email,
            Password = "Password1!"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.Equal(email, auth!.User.Email);
        Assert.False(string.IsNullOrWhiteSpace(auth.Token));
    }

    [Fact]
    public async Task Login_AnswersAWrongPasswordAndAnUnknownEmailIdentically()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var email = $"auth-{Guid.NewGuid():N}@doggodex.test";
        using var client = factory.CreateClient();

        using var registered = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest
        {
            Email = email,
            Password = "Password1!",
            Role = UserRole.Owner
        });
        Assert.Equal(HttpStatusCode.OK, registered.StatusCode);

        using var wrongPassword = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Email = email,
            Password = "WrongPassword1!"
        });

        using var unknownEmail = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Email = $"nobody-{Guid.NewGuid():N}@doggodex.test",
            Password = "Password1!"
        });

        // Same status and same words: otherwise the endpoint tells an attacker which addresses exist.
        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
        Assert.Equal(
            await wrongPassword.Content.ReadAsStringAsync(),
            await unknownEmail.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Me_NeedsAToken()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        using var anonymous = factory.CreateClient();

        using var response = await anonymous.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_RefusesATamperedToken()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (_, auth) = await factory.RegisterAsync();
        using var client = factory.CreateClient();

        // Flip a character in the signature: still a well-formed JWT, no longer this user's.
        var parts = auth.Token.Split('.');
        var signature = parts[2].ToCharArray();
        signature[0] = signature[0] == 'A' ? 'B' : 'A';
        parts[2] = new string(signature);

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", string.Join('.', parts));

        using var response = await client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_RefusesGarbageInTheHeader()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-token");

        using var response = await client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}

