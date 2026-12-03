using System.Net;
using System.Net.Http.Json;
using DoggoDex.Shared.Auth;
using DoggoDex.Shared.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DoggoDex.Tests.Integration;

/// <summary>
/// Account lockout (DOG-9): five consecutive failures lock an address for the configured window, an address with
/// no account behaves exactly like a real one, a success resets the counter, and the lock lifts when the clock
/// passes it.
/// </summary>
/// <remarks>
/// Every test runs against a host whose <see cref="TimeProvider"/> is a fake, so the five-minute window is skipped
/// rather than slept through — and the code under test is the same code production runs, because the tracker reads
/// the clock through that abstraction.
/// </remarks>
[Collection(ApiCollection.Name)]
public class LockoutTests(ApiFactory factory)
{
    private const string Password = "Password1!";

    [Fact]
    public async Task FiveWrongPasswords_LockTheAddress_EvenForTheRightPassword()
    {
        if (!ApiFactory.HasDatabase)
        {
            return; // Requires Postgres; skipped without ConnectionStrings__DefaultConnection.
        }

        var clock = new FakeClock();
        using var app = HostWithClock(clock);
        using var client = app.CreateClient();

        var email = await RegisterAsync(client);

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            using var failed = await LoginAsync(client, email, "Wrong1wrong");
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        using var locked = await LoginAsync(client, email, Password);

        Assert.Equal(HttpStatusCode.TooManyRequests, locked.StatusCode);
        Assert.Contains("Too many sign-in attempts", await locked.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        // The client is told how long to wait: five minutes, rounded up.
        var retryAfter = locked.Headers.RetryAfter!.Delta!.Value;
        Assert.InRange(retryAfter.TotalSeconds, 295, 300);
    }

    [Fact]
    public async Task AnAddressWithNoAccount_LocksExactlyLikeARealOne()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var clock = new FakeClock();
        using var app = HostWithClock(clock);
        using var client = app.CreateClient();

        var real = await RegisterAsync(client);
        var unknown = $"nobody-{Guid.NewGuid():N}@doggodex.test";

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            using var failed = await LoginAsync(client, unknown, "Wrong1wrong");
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        using var unknownLocked = await LoginAsync(client, unknown, Password);

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            using var failed = await LoginAsync(client, real, "Wrong1wrong");
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        using var realLocked = await LoginAsync(client, real, Password);

        // Same status, same headers, same body — nothing says whether the address exists.
        Assert.Equal(HttpStatusCode.TooManyRequests, unknownLocked.StatusCode);
        Assert.Equal(realLocked.StatusCode, unknownLocked.StatusCode);
        Assert.Equal(
            await realLocked.Content.ReadAsStringAsync(),
            await unknownLocked.Content.ReadAsStringAsync());
        Assert.Equal(realLocked.Headers.RetryAfter?.ToString(), unknownLocked.Headers.RetryAfter?.ToString());
    }

    [Fact]
    public async Task ASuccessfulSignIn_ResetsTheCounter()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var clock = new FakeClock();
        using var app = HostWithClock(clock);
        using var client = app.CreateClient();

        var email = await RegisterAsync(client);

        for (var attempt = 1; attempt <= 4; attempt++)
        {
            using var failed = await LoginAsync(client, email, "Wrong1wrong");
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        using var success = await LoginAsync(client, email, Password);
        Assert.Equal(HttpStatusCode.OK, success.StatusCode);

        // Four more failures would be nine in a row if the success had not cleared them; they must not lock.
        for (var attempt = 1; attempt <= 4; attempt++)
        {
            using var failed = await LoginAsync(client, email, "Wrong1wrong");
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        using var stillAllowed = await LoginAsync(client, email, Password);
        Assert.Equal(HttpStatusCode.OK, stillAllowed.StatusCode);
    }

    [Fact]
    public async Task TheLockLifts_WhenTheWindowHasPassed()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var clock = new FakeClock();
        using var app = HostWithClock(clock);
        using var client = app.CreateClient();

        var email = await RegisterAsync(client);

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            using var failed = await LoginAsync(client, email, "Wrong1wrong");
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        using var locked = await LoginAsync(client, email, Password);
        Assert.Equal(HttpStatusCode.TooManyRequests, locked.StatusCode);

        clock.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));

        using var unlocked = await LoginAsync(client, email, Password);
        Assert.Equal(HttpStatusCode.OK, unlocked.StatusCode);
    }

    [Fact]
    public async Task CountersAreKeptPerAddress()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var clock = new FakeClock();
        using var app = HostWithClock(clock);
        using var client = app.CreateClient();

        var locked = await RegisterAsync(client);
        var innocent = await RegisterAsync(client);

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            using var failed = await LoginAsync(client, locked, "Wrong1wrong");
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        using var lockedOut = await LoginAsync(client, locked, Password);
        Assert.Equal(HttpStatusCode.TooManyRequests, lockedOut.StatusCode);

        // A different address is untouched by the first one's failures.
        using var other = await LoginAsync(client, innocent, Password);
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
    }

    private WebApplicationFactory<Program> HostWithClock(FakeClock clock) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
        }));

    private static async Task<string> RegisterAsync(HttpClient client)
    {
        var email = $"lockout-{Guid.NewGuid():N}@doggodex.test";

        using var response = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest
        {
            Email = email,
            Password = Password,
            Role = UserRole.Owner
        });

        response.EnsureSuccessStatusCode();

        return email;
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string email, string password) =>
        client.PostAsJsonAsync("/api/auth/login", new LoginRequest { Email = email, Password = password });
}

/// <summary>
/// A <see cref="TimeProvider"/> the test moves by hand. Only the wall clock is needed — nothing under test asks
/// for a timer — so <see cref="GetUtcNow"/> is the whole implementation.
/// </summary>
internal sealed class FakeClock : TimeProvider
{
    public FakeClock() => Now = DateTimeOffset.UtcNow;

    public DateTimeOffset Now { get; private set; }

    public override DateTimeOffset GetUtcNow() => Now;

    public void Advance(TimeSpan by) => Now += by;
}
