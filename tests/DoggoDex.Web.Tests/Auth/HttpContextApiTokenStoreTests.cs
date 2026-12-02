using System.Collections.Concurrent;
using System.Security.Claims;
using DoggoDex.Web.Api;
using DoggoDex.Web.Auth;
using DoggoDex.Web.Tests.Testing;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace DoggoDex.Web.Tests.Auth;

/// <summary>
/// Who a request speaks for. The store is a <b>singleton</b> shared by every client for the life of the
/// application, so these tests are mostly about the two ways that can go wrong: a request pretending to be
/// nobody (silently anonymous API calls) and a request pretending to be somebody else (one user's actions
/// recorded against another).
/// </summary>
public class HttpContextApiTokenStoreTests
{
    private const string CookieToken = "the.signed-in.users.token";
    private const string DevelopmentToken = "the.configured.development.token";

    [Fact]
    public void SignedInUser_SendsTheirOwnToken()
    {
        var accessor = new HttpContextAccessor { HttpContext = RequestFor(CookieToken) };

        Assert.Equal(CookieToken, Store(accessor).Token);
    }

    [Fact]
    public void TheCookieWins_OverTheDevelopmentToken()
    {
        // Both exist; the person who signed in is who the request must speak for.
        var accessor = new HttpContextAccessor { HttpContext = RequestFor(CookieToken) };

        Assert.Equal(CookieToken, Store(accessor, DevelopmentToken).Token);
    }

    [Fact]
    public void NobodySignedIn_FallsBackToTheDevelopmentToken()
    {
        // No HttpContext at all is what a unit test or a background caller sees.
        Assert.Equal(DevelopmentToken, Store(new HttpContextAccessor(), DevelopmentToken).Token);
    }

    [Fact]
    public void SignedOutRequest_FallsBackToTheDevelopmentToken()
    {
        var accessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity()) }
        };

        Assert.Equal(DevelopmentToken, Store(accessor, DevelopmentToken).Token);
    }

    [Fact]
    public void NobodySignedIn_NoToken_OutsideDevelopment()
    {
        // The configured key is refused outside Development even when the store is built by hand, so this
        // second line of defence does not depend on the startup check in AddDoggoDexApi.
        var store = new HttpContextApiTokenStore(
            new HttpContextAccessor(),
            Config(DevelopmentToken),
            new TestHostEnvironment("Production"));

        Assert.Null(store.Token);
    }

    [Fact]
    public void AnAuthenticatedUserWithoutTheTokenClaim_FallsBackInsteadOfThrowing()
    {
        var identity = new ClaimsIdentity([new Claim(AuthClaims.Email, "someone@example.test")], "test");
        var accessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };

        Assert.Equal(DevelopmentToken, Store(accessor, DevelopmentToken).Token);
    }

    /// <summary>
    /// The requirement this store exists to satisfy: two people browsing at the same time must never see each
    /// other's token, even though they share one store instance. <see cref="HttpContextAccessor"/> resolves the
    /// request through an <c>AsyncLocal</c>, so the store has to read it per call — caching it, or injecting a
    /// scoped service into the pooled <c>HttpClient</c> pipeline, is exactly what this test would catch.
    /// </summary>
    [Fact]
    public async Task ConcurrentRequests_NeverSeeEachOthersToken()
    {
        var accessor = new HttpContextAccessor();

        // No development fallback: any leak shows up as the wrong token rather than as a plausible one.
        var store = Store(accessor, configuredToken: null);

        const int readers = 8;
        const int readsPerReader = 200;

        var observed = new ConcurrentBag<(string Expected, string? Actual)>();

        var tasks = Enumerable.Range(0, readers).Select(index => Task.Run(async () =>
        {
            var token = $"user-{index}.token";
            accessor.HttpContext = RequestFor(token);

            for (var read = 0; read < readsPerReader; read++)
            {
                // Yields between reads so the readers interleave instead of running one after another.
                await Task.Yield();
                observed.Add((token, store.Token));
            }
        }));

        await Task.WhenAll(tasks);

        Assert.Equal(readers * readsPerReader, observed.Count);
        Assert.All(observed, entry => Assert.Equal(entry.Expected, entry.Actual));
    }

    private static HttpContextApiTokenStore Store(
        IHttpContextAccessor accessor,
        string? configuredToken = DevelopmentToken,
        string environmentName = "Development") =>
        new(accessor, Config(configuredToken), new TestHostEnvironment(environmentName));

    private static DefaultHttpContext RequestFor(string token)
    {
        var identity = new ClaimsIdentity(
            [
                new Claim(AuthClaims.Subject, Guid.NewGuid().ToString()),
                new Claim(AuthClaims.Email, "person@example.test"),
                new Claim(AuthClaims.Token, token)
            ],
            authenticationType: AuthCookie.Scheme);

        return new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
    }

    private static IConfiguration Config(string? accessToken) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [ApiConfiguration.AccessTokenKey] = accessToken
            })
            .Build();
}
