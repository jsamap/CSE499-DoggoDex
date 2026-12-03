using System.Net;
using System.Net.Http.Json;
using DoggoDex.Shared.Establishments;
using DoggoDex.Shared.Models;
using DoggoDex.Shared.Profiles;
using DoggoDex.Shared.Reviews;

namespace DoggoDex.Tests.Integration;

/// <summary>
/// The other half of authorization: not "may this role do it" but "may this account do it to that row". Every
/// test here is two accounts, one of whom must not reach the other's data. The API answers 403 (not 404) when
/// the row exists and the caller is refused, and 404 when the caller has nothing to act on.
/// </summary>
[Collection(ApiCollection.Name)]
public class OwnershipTests(ApiFactory factory)
{
    [Fact]
    public async Task ASecondOwner_CannotEditOrDeleteSomeoneElsesDog()
    {
        if (!ApiFactory.HasDatabase)
        {
            return; // Requires Postgres; skipped without ConnectionStrings__DefaultConnection.
        }

        var (first, dog) = await OwnerWithDogAsync("First");
        var (second, _) = await OwnerWithDogAsync("Second");

        using var update = await second.PutAsJsonAsync($"/api/dogs/{dog.Id}", new DogUpsertRequest
        {
            Name = "Hijacked",
            Breed = "Not Yours"
        });
        Assert.Equal(HttpStatusCode.Forbidden, update.StatusCode);

        using var delete = await second.DeleteAsync($"/api/dogs/{dog.Id}");
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);

        // ...and the row is untouched: a 403 that still wrote would be the worst of both worlds.
        var stillThere = await first.GetFromJsonAsync<DogResponse>($"/api/dogs/{dog.Id}");
        Assert.Equal("Ownership Probe Dog First", stillThere!.Name);
    }

    [Fact]
    public async Task AnOwnerOnlyEverUpdatesTheirOwnProfile()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (first, firstOwner) = await OwnerProfileAsync("First");
        var (second, secondOwner) = await OwnerProfileAsync("Second");

        using var response = await first.PutAsJsonAsync("/api/owners/me", new OwnerUpsertRequest
        {
            Name = "First Renamed",
            Bio = "Changed by its own account."
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var mine = await first.GetFromJsonAsync<OwnerResponse>("/api/owners/me");
        var theirs = await second.GetFromJsonAsync<OwnerResponse>("/api/owners/me");

        Assert.Equal("First Renamed", mine!.Name);
        Assert.Equal(secondOwner.Name, theirs!.Name);
        Assert.NotEqual(mine.Id, theirs.Id);
        Assert.NotEqual(firstOwner.Id, secondOwner.Id);
    }

    [Fact]
    public async Task ASecondBusiness_CannotEditSomeoneElsesEstablishment()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (first, establishment) = await BusinessWithEstablishmentAsync("First Cafe");
        var (second, _) = await BusinessWithEstablishmentAsync("Second Cafe");

        // PUT /me is scoped by the token, so there is no id to aim at: the second business can only ever reach
        // its own row, and the first one is not on offer.
        using var response = await second.PutAsJsonAsync("/api/establishments/me", new EstablishmentUpsertRequest
        {
            Name = "Hijacked Cafe"
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var untouched = await first.GetFromJsonAsync<EstablishmentResponse>("/api/establishments/me");
        Assert.Equal(establishment.Name, untouched!.Name);
    }

    [Fact]
    public async Task CreatingASecondEstablishmentUnderTheSameAccount_IsAConflict()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (client, establishment) = await BusinessWithEstablishmentAsync("Only Cafe");

        using var response = await client.PostAsJsonAsync("/api/establishments", new EstablishmentUpsertRequest
        {
            Name = "Another Cafe"
        });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.NotEqual(Guid.Empty, establishment.Id);
    }


    [Fact]
    public async Task AReviewer_CannotEditOrDeleteSomeoneElsesReview()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (_, dog) = await OwnerWithDogAsync("Reviewed");

        var (reviewer, _) = await factory.RegisterAsync(UserRole.Community);
        using var reviewerClient = reviewer;

        using var created = await reviewerClient.PostAsJsonAsync("/api/reviews", NewReview(dog.Id));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var review = await created.Content.ReadFromJsonAsync<ReviewResponse>();

        var (intruder, _) = await factory.RegisterAsync(UserRole.Community);
        using var intruderClient = intruder;

        using var update = await intruderClient.PutAsJsonAsync($"/api/reviews/{review!.Id}", new UpdateReviewRequest
        {
            LeashManners = 1,
            NoiseControl = 1,
            SocialReactivity = 1,
            OwnerAttentiveness = 1,
            Cleanliness = 1
        });
        Assert.Equal(HttpStatusCode.Forbidden, update.StatusCode);

        using var delete = await intruderClient.DeleteAsync($"/api/reviews/{review.Id}");
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);

        var untouched = await reviewerClient.GetFromJsonAsync<ReviewResponse>($"/api/reviews/{review.Id}");
        Assert.Equal(5, untouched!.LeashManners);
    }

    private static CreateReviewRequest NewReview(Guid dogId) => new()
    {
        DogId = dogId,
        LeashManners = 5,
        NoiseControl = 5,
        SocialReactivity = 5,
        OwnerAttentiveness = 5,
        Cleanliness = 5
    };

    private async Task<(HttpClient Client, DogResponse Dog)> OwnerWithDogAsync(string label)
    {
        var (client, _) = await factory.RegisterAsync(UserRole.Owner);

        using var owner = await client.PostAsJsonAsync("/api/owners", new OwnerUpsertRequest
        {
            Name = $"Ownership Probe Owner {label}"
        });
        owner.EnsureSuccessStatusCode();

        using var dog = await client.PostAsJsonAsync("/api/dogs", new DogUpsertRequest
        {
            Name = $"Ownership Probe Dog {label}",
            Breed = "Test Hound",
            Age = 3
        });
        dog.EnsureSuccessStatusCode();

        return (client, (await dog.Content.ReadFromJsonAsync<DogResponse>())!);
    }

    /// <summary>The same, for a caller that needs the owner profile rather than the dog.</summary>
    private async Task<(HttpClient Client, OwnerResponse Owner)> OwnerProfileAsync(string label)
    {
        var (client, _) = await OwnerWithDogAsync(label);
        var profile = await client.GetFromJsonAsync<OwnerResponse>("/api/owners/me");
        return (client, profile!);
    }

    private async Task<(HttpClient Client, EstablishmentResponse Establishment)> BusinessWithEstablishmentAsync(
        string name)
    {
        var (client, _) = await factory.RegisterAsync(UserRole.Establishment);

        using var response = await client.PostAsJsonAsync("/api/establishments", new EstablishmentUpsertRequest
        {
            Name = $"Ownership Probe {name}"
        });
        response.EnsureSuccessStatusCode();

        return (client, (await response.Content.ReadFromJsonAsync<EstablishmentResponse>())!);
    }
}
