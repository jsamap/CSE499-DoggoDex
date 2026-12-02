using System.Net;
using DoggoDex.Web.Api;
using DoggoDex.Web.Tests.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace DoggoDex.Web.Tests.Account;

/// <summary>
/// <c>GET /dogs/{id}</c> — the address dogs had before profiles were slugs. It redirects to <c>/p/{slug}</c>
/// rather than 404-ing, so a bookmark or a link pasted into a chat still lands on the profile.
/// </summary>
public class LegacyDogRouteTests
{
    private static readonly Guid DogId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    [Fact]
    public async Task AnOldDogUrl_RedirectsToTheSlug()
    {
        using var app = new WebApp(services => services.AddSingleton<IDogApi>(new FakeDogApi()));
        using var browser = app.CreateBrowser();

        var response = await browser.GetAsync($"/dogs/{DogId}");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal($"/p/{FakeDogApi.DefaultSlug}", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task ADogWithoutASlug_FallsBackToItsShareableId()
    {
        var dogs = new FakeDogApi { Slug = "" };
        using var app = new WebApp(services => services.AddSingleton<IDogApi>(dogs));
        using var browser = app.CreateBrowser();

        var response = await browser.GetAsync($"/dogs/{DogId}");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/p/def456abc123", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task AnUnknownDog_IsA404()
    {
        using var app = new WebApp(services => services.AddSingleton<IDogApi>(new FakeDogApi()));
        using var browser = app.CreateBrowser();

        var response = await browser.GetAsync($"/dogs/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task AnUnreachableApi_IsA503_NotA404()
    {
        // The dog probably still exists; the service that has to resolve it is what is broken.
        using var app = new WebApp(services => services.AddSingleton<IDogApi, UnreachableDogApi>());
        using var browser = app.CreateBrowser();

        var response = await browser.GetAsync($"/dogs/{DogId}");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }
}

/// <summary>A dog client that cannot reach the API at all.</summary>
internal sealed class UnreachableDogApi : IDogApi
{
    public Task<AccountOutcome<Shared.Profiles.DogResponse>> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        throw new HttpRequestException("Connection refused.");

    public Task<AccountOutcome<Shared.Profiles.DogResponse>> CreateAsync(
        Shared.Profiles.DogUpsertRequest request,
        CancellationToken cancellationToken = default) =>
        throw new HttpRequestException("Connection refused.");

    public Task<AccountOutcome<Shared.Profiles.DogResponse>> UpdateAsync(
        Guid id,
        Shared.Profiles.DogUpsertRequest request,
        CancellationToken cancellationToken = default) =>
        throw new HttpRequestException("Connection refused.");

    public Task<AccountOutcome<Shared.Profiles.DogResponse>> RemoveAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        throw new HttpRequestException("Connection refused.");
}
