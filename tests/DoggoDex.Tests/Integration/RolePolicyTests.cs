using System.Net;
using System.Net.Http.Json;
using DoggoDex.Shared.Establishments;
using DoggoDex.Shared.Models;
using DoggoDex.Shared.Profiles;
using DoggoDex.Shared.Reviews;

namespace DoggoDex.Tests.Integration;

/// <summary>
/// <see cref="DoggoDex.Api.Auth.Policies"/> from the outside: an Owner may not act as a business, a business
/// may not act as an owner, Community accounts may not create either, and anonymous callers get 401 rather
/// than 403. A 403 means the policy ran and said no; 401 would mean it never saw a user.
/// </summary>
[Collection(ApiCollection.Name)]
public class RolePolicyTests(ApiFactory factory)
{
    private static readonly OwnerUpsertRequest NewOwner = new() { Name = "Probe Owner" };
    private static readonly EstablishmentUpsertRequest NewEstablishment = new() { Name = "Probe Cafe" };
    private static readonly DogUpsertRequest NewDog = new() { Name = "Probe Dog", Breed = "Test" };

    [Fact]
    public async Task ACommunityAccount_CannotCreateAnOwnerProfileOrAnEstablishment()
    {
        if (!ApiFactory.HasDatabase)
        {
            return; // Requires Postgres; skipped without ConnectionStrings__DefaultConnection.
        }

        using var client = await factory.CreateAuthenticatedClientAsync(UserRole.Community);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/owners", NewOwner)).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync("/api/establishments", NewEstablishment)).StatusCode);
    }

    [Fact]
    public async Task AnOwner_CanCreateAnOwnerProfile_ButNotAnEstablishment()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        using var client = await factory.CreateAuthenticatedClientAsync(UserRole.Owner);

        using var owner = await client.PostAsJsonAsync("/api/owners", NewOwner);
        Assert.Equal(HttpStatusCode.Created, owner.StatusCode);

        using var establishment = await client.PostAsJsonAsync("/api/establishments", NewEstablishment);
        Assert.Equal(HttpStatusCode.Forbidden, establishment.StatusCode);
    }

    [Fact]
    public async Task ABusinessAccount_CanCreateAnEstablishment_ButNotADog()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        using var client = await factory.CreateAuthenticatedClientAsync(UserRole.Establishment);

        using var establishment = await client.PostAsJsonAsync("/api/establishments", NewEstablishment);
        Assert.Equal(HttpStatusCode.Created, establishment.StatusCode);

        using var dog = await client.PostAsJsonAsync("/api/dogs", NewDog);
        Assert.Equal(HttpStatusCode.Forbidden, dog.StatusCode);
    }

    [Fact]
    public async Task TheMeRoutes_AreRefusedToTheWrongRole()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        using var owner = await factory.CreateAuthenticatedClientAsync(UserRole.Owner);
        using var business = await factory.CreateAuthenticatedClientAsync(UserRole.Establishment);
        using var community = await factory.CreateAuthenticatedClientAsync(UserRole.Community);

        // An owner on the business route, a business on the owner route, and Community on both.
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync("/api/establishments/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await business.GetAsync("/api/owners/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await community.GetAsync("/api/owners/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await community.GetAsync("/api/establishments/me")).StatusCode);
    }

    [Fact]
    public async Task AnonymousCallers_Get401NotForbidden()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        using var anonymous = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/owners/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/establishments/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/api/dogs", NewDog)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/search?q=dog")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/profiles/anything")).StatusCode);
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await anonymous.PostAsJsonAsync("/api/reviews", NewReview(Guid.NewGuid()))).StatusCode);
    }

    [Fact]
    public async Task ThePublicReads_StayAnonymous()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var dogId = await SeedOwnerAndDogAsync();
        using var anonymous = factory.CreateClient();

        // A printed profile link must not send a visitor to a sign-in page (docs/KNOWN-GAPS.md).
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync("/api/dogs")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync($"/api/dogs/{dogId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync($"/api/reviews?dogId={dogId}")).StatusCode);
    }

    [Fact]
    public async Task ACommunityAccount_ReviewsAsCommunity_NotAsAnOwner()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var dogId = await SeedOwnerAndDogAsync();
        using var client = await factory.CreateAuthenticatedClientAsync(UserRole.Community);

        using var response = await client.PostAsJsonAsync("/api/reviews", NewReview(dogId));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        // The reviewer's type comes from the token, never from the request body.
        var review = await response.Content.ReadFromJsonAsync<ReviewResponse>();
        Assert.Equal(ReviewerType.Community, review!.ReviewerType);
    }

    private static CreateReviewRequest NewReview(Guid dogId) => new()
    {
        DogId = dogId,
        LeashManners = 4,
        NoiseControl = 4,
        SocialReactivity = 4,
        OwnerAttentiveness = 4,
        Cleanliness = 4
    };

    private async Task<Guid> SeedOwnerAndDogAsync()
    {
        var (client, _) = await factory.RegisterAsync(UserRole.Owner);
        using var registration = client;

        using var ownerResponse = await client.PostAsJsonAsync("/api/owners", new OwnerUpsertRequest
        {
            Name = $"Policy Probe Owner {Guid.NewGuid():N}"[..24]
        });
        ownerResponse.EnsureSuccessStatusCode();

        using var dogResponse = await client.PostAsJsonAsync("/api/dogs", new DogUpsertRequest
        {
            Name = "Policy Probe Dog",
            Breed = "Test Hound"
        });
        dogResponse.EnsureSuccessStatusCode();

        var dog = await dogResponse.Content.ReadFromJsonAsync<DogResponse>();
        return dog!.Id;
    }
}
