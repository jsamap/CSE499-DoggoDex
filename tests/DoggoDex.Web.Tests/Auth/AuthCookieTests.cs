using System.Security.Claims;
using DoggoDex.Shared.Auth;
using DoggoDex.Shared.Models;
using DoggoDex.Web.Auth;
using DoggoDex.Web.Tests.Testing;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace DoggoDex.Web.Tests.Auth;

/// <summary>
/// The cookie is the session. These tests pin what it says: the claims inside it, and a lifetime that is the
/// API token's own expiry — a cookie that outlives its token would keep a visitor "signed in" on pages that
/// could only ever answer 401.
/// </summary>
public class AuthCookieTests
{
    private static readonly DateTimeOffset TokenExpiry = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

    [Fact]
    public void TheCookieExpires_WithTheToken()
    {
        var response = Response(TestJwt.WithExpiry(TokenExpiry), expiresAtUtc: TokenExpiry.UtcDateTime.AddHours(9));

        // The token's own exp wins over the DTO's copy of it, which the JWT writer rounded to seconds.
        Assert.Equal(TokenExpiry, AuthCookie.ExpiresAt(response));
        Assert.Equal(TokenExpiry, AuthCookie.Properties(response).ExpiresUtc);
    }

    [Fact]
    public void TheCookieExpires_WithTheResponsesExpiry_WhenTheTokenCarriesNone()
    {
        var response = Response(TestJwt.WithoutExpiry(), expiresAtUtc: TokenExpiry.UtcDateTime);

        Assert.Equal(TokenExpiry, AuthCookie.ExpiresAt(response));
    }

    [Fact]
    public void TheCookieExpires_FallsBackToTheDefaultLifetime_ForAnUnreadableToken()
    {
        var response = Response(TestJwt.Malformed, expiresAtUtc: default);

        var expires = AuthCookie.ExpiresAt(response);

        Assert.InRange(
            expires,
            DateTimeOffset.UtcNow.Add(AuthCookie.FallbackLifetime).AddMinutes(-1),
            DateTimeOffset.UtcNow.Add(AuthCookie.FallbackLifetime).AddMinutes(1));
    }

    [Fact]
    public void TheSessionCannotSlidePastItsToken()
    {
        var properties = AuthCookie.Properties(Response(TestJwt.WithExpiry(TokenExpiry), TokenExpiry.UtcDateTime));

        Assert.True(properties.IsPersistent);
        Assert.False(properties.AllowRefresh);
    }

    [Fact]
    public void TheTicketCarriesTheUsersClaimsAndTheirRawToken()
    {
        var token = TestJwt.WithExpiry(
            TokenExpiry,
            subject: Guid.NewGuid(),
            role: "Owner",
            email: "owner@example.test");

        var user = AuthCookie.Principal(Response(token, TokenExpiry.UtcDateTime));

        Assert.Equal("owner@example.test", AuthClaims.DisplayName(user));
        Assert.True(user.IsInRole(nameof(UserRole.Owner)));
        Assert.Equal(UserRole.Owner, AuthClaims.RoleOf(user));
        Assert.NotNull(AuthClaims.SubjectOf(user));

        // The token itself rides along, encrypted, so the API clients have something to present.
        Assert.Equal(token, AuthClaims.TokenOf(user));
    }

    [Fact]
    public void SignedInAlready_CarriesNoToken()
    {
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity());

        Assert.Null(AuthClaims.TokenOf(anonymous));
        Assert.Null(AuthClaims.DisplayName(anonymous));
        Assert.Null(AuthClaims.RoleOf(anonymous));
    }

    [Theory]
    [InlineData("Development", CookieSecurePolicy.SameAsRequest)]
    [InlineData("Staging", CookieSecurePolicy.Always)]
    [InlineData("Production", CookieSecurePolicy.Always)]
    public void TheCookieIsHttpOnlyLax_AndSecureOutsideDevelopment(
        string environmentName,
        CookieSecurePolicy expectedSecurePolicy)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDoggoDexAuth(new TestHostEnvironment(environmentName));

        using var provider = services.BuildServiceProvider();
        var options = provider
            .GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(AuthCookie.Scheme);

        Assert.Equal(AuthCookie.Scheme, options.Cookie.Name);
        Assert.True(options.Cookie.HttpOnly);
        Assert.Equal(SameSiteMode.Lax, options.Cookie.SameSite);
        Assert.Equal(expectedSecurePolicy, options.Cookie.SecurePolicy);

        Assert.Equal("/login", options.LoginPath);
        Assert.Equal("/login", AuthCookie.LoginPath);
        Assert.Equal("/logout", AuthEndpoints.LogoutPath);

        // No sliding: an extended session would outlive the token.
        Assert.False(options.SlidingExpiration);
        Assert.Equal(AuthCookie.FallbackLifetime, options.ExpireTimeSpan);
    }

    [Fact]
    public void TheCookieExpires_WithTheRefreshToken_WhenThereIsOne()
    {
        var response = Response(TestJwt.WithExpiry(TokenExpiry), TokenExpiry.UtcDateTime);
        response.RefreshToken = "an-opaque-refresh-token";
        response.RefreshExpiresAtUtc = TokenExpiry.UtcDateTime.AddDays(7);

        // DOG-9: the session ends when it can no longer be renewed, not when one access token does.
        Assert.Equal(TokenExpiry.AddDays(7), AuthCookie.ExpiresAt(response));
        Assert.Equal(TokenExpiry.AddDays(7), AuthCookie.Properties(response).ExpiresUtc);

        // Both values ride inside the encrypted ticket, which is how a later request renews without a round trip
        // to find out who it is.
        var user = AuthCookie.Principal(response);
        Assert.Equal("an-opaque-refresh-token", AuthClaims.RefreshTokenOf(user));
        Assert.Equal(TokenExpiry.AddDays(7), AuthClaims.RefreshExpiresAtOf(user));
    }

    [Fact]
    public void AUserWithoutARefreshToken_StillHasASession()
    {
        // A cookie written before DOG-9, or by an API that issued no refresh token: it must still work, and must
        // simply have nothing to renew with.
        var user = AuthCookie.Principal(Response(TestJwt.WithExpiry(TokenExpiry), TokenExpiry.UtcDateTime));

        Assert.Null(AuthClaims.RefreshTokenOf(user));
        Assert.Null(AuthClaims.RefreshExpiresAtOf(user));
        Assert.Equal(TokenExpiry, AuthCookie.ExpiresAt(Response(TestJwt.WithExpiry(TokenExpiry), TokenExpiry.UtcDateTime)));
    }

    private static AuthResponse Response(string token, DateTime expiresAtUtc) => new()
    {
        Token = token,
        ExpiresAtUtc = expiresAtUtc,
        User = new UserInfo
        {
            Id = Guid.NewGuid(),
            Email = "owner@example.test",
            Role = UserRole.Owner
        }
    };
}
