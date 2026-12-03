using System.Net;
using System.Net.Http.Json;
using DoggoDex.Shared.Models;
using DoggoDex.Shared.Profiles;
using DoggoDex.Shared.Reviews;

namespace DoggoDex.Tests.Integration;

/// <summary>
/// The review endpoints that exist on main (DOG-21/22), and the aggregate they feed: posting a review updates
/// the target's <c>AggregateRating</c>/<c>ReviewCount</c>, editing it moves the average, deleting it puts the
/// target back to "no reviews". The unique constraint per reviewer and target is exercised too, because the
/// web form has to show something useful when a second attempt is refused.
/// </summary>
[Collection(ApiCollection.Name)]
public class ReviewsApiTests(ApiFactory factory)
{
    [Fact]
    public async Task PostingAReview_StoresIt_AndMovesTheAggregate()
    {
        if (!ApiFactory.HasDatabase)
        {
            return; // Requires Postgres; skipped without ConnectionStrings__DefaultConnection.
        }

        var (ownerClient, dog) = await OwnerWithDogAsync();
        var (reviewer, _) = await factory.RegisterAsync(UserRole.Community);
        using var reviewClient = reviewer;

        using var created = await reviewClient.PostAsJsonAsync("/api/reviews", Scores(dog.Id, 4));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var review = await created.Content.ReadFromJsonAsync<ReviewResponse>();
        Assert.Equal(4.00m, review!.OverallRating);
        Assert.Equal(ModerationStatus.Approved, review.ModerationStatus);
        Assert.Equal(dog.Id, review.DogId);

        // It shows up in the list a profile page reads.
        var listed = await reviewClient.GetFromJsonAsync<List<ReviewResponse>>($"/api/reviews?dogId={dog.Id}");
        Assert.Contains(listed!, item => item.Id == review.Id);

        // ...and in the profile lookup the web app renders (reviews need a token, unlike the dog itself).
        var profile = await reviewClient.GetFromJsonAsync<ProfileLookupResponse>($"/api/profiles/{dog.Slug}");
        Assert.Equal(1, profile!.ReviewCount);
        Assert.Equal(4.0, profile.AverageRating);

        // The owner's own view of the dog carries it too.
        var refreshed = await ownerClient.GetFromJsonAsync<DogResponse>($"/api/dogs/{dog.Id}");
        Assert.Equal(1, refreshed!.ReviewCount);
        Assert.Equal(4.00m, refreshed.AggregateRating);
    }

    [Fact]
    public async Task TwoReviews_Average_AndDeletingOnePutsTheAggregateBack()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (_, dog) = await OwnerWithDogAsync();

        var (high, _) = await factory.RegisterAsync(UserRole.Community);
        using var highClient = high;
        using var five = await highClient.PostAsJsonAsync("/api/reviews", Scores(dog.Id, 5));
        Assert.Equal(HttpStatusCode.Created, five.StatusCode);
        var fiveReview = await five.Content.ReadFromJsonAsync<ReviewResponse>();

        var (low, _) = await factory.RegisterAsync(UserRole.Community);
        using var lowClient = low;
        using var one = await lowClient.PostAsJsonAsync("/api/reviews", Scores(dog.Id, 1));
        Assert.Equal(HttpStatusCode.Created, one.StatusCode);

        var averaged = await highClient.GetFromJsonAsync<DogResponse>($"/api/dogs/{dog.Id}");
        Assert.Equal(2, averaged!.ReviewCount);
        Assert.Equal(3.00m, averaged.AggregateRating);      // (5 + 1) / 2

        using var deleted = await highClient.DeleteAsync($"/api/reviews/{fiveReview!.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        var afterDelete = await highClient.GetFromJsonAsync<DogResponse>($"/api/dogs/{dog.Id}");
        Assert.Equal(1, afterDelete!.ReviewCount);
        Assert.Equal(1.00m, afterDelete.AggregateRating);
    }

    [Fact]
    public async Task EditingAReview_MovesTheAggregate()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (_, dog) = await OwnerWithDogAsync();
        var (reviewer, _) = await factory.RegisterAsync(UserRole.Community);
        using var client = reviewer;

        using var created = await client.PostAsJsonAsync("/api/reviews", Scores(dog.Id, 2));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var review = await created.Content.ReadFromJsonAsync<ReviewResponse>();

        using var updated = await client.PutAsJsonAsync($"/api/reviews/{review!.Id}", new UpdateReviewRequest
        {
            LeashManners = 5,
            NoiseControl = 5,
            SocialReactivity = 5,
            OwnerAttentiveness = 5,
            Cleanliness = 5,
            WrittenFeedback = "Changed my mind, lovely dog."
        });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);

        var dogAfter = await client.GetFromJsonAsync<DogResponse>($"/api/dogs/{dog.Id}");
        Assert.Equal(5.00m, dogAfter!.AggregateRating);
        Assert.Equal(1, dogAfter.ReviewCount);
    }


    [Fact]
    public async Task ASecondReviewForTheSameTarget_IsAConflict()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (_, dog) = await OwnerWithDogAsync();
        var (reviewer, _) = await factory.RegisterAsync(UserRole.Community);
        using var client = reviewer;

        using var first = await client.PostAsJsonAsync("/api/reviews", Scores(dog.Id, 4));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        using var second = await client.PostAsJsonAsync("/api/reviews", Scores(dog.Id, 2));

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.False(string.IsNullOrWhiteSpace((await second.Content.ReadFromJsonAsync<ApiProblem>())!.Title));
    }

    [Fact]
    public async Task ReviewingYourOwnDog_IsRefused()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (ownerClient, dog) = await OwnerWithDogAsync();

        using var response = await ownerClient.PostAsJsonAsync("/api/reviews", Scores(dog.Id, 5));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            "You cannot review your own dog.",
            (await response.Content.ReadFromJsonAsync<ApiProblem>())!.Title);
    }

    [Theory]
    [InlineData(true, true)]     // both targets
    [InlineData(false, false)]   // neither
    public async Task AReviewNeedsExactlyOneTarget(bool withOwner, bool withDog)
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (_, dog) = await OwnerWithDogAsync();
        var (reviewer, _) = await factory.RegisterAsync(UserRole.Community);
        using var client = reviewer;

        var request = Scores(dog.Id, 4);
        request.DogId = withDog ? dog.Id : null;
        request.OwnerId = withOwner ? Guid.NewGuid() : null;

        using var response = await client.PostAsJsonAsync("/api/reviews", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public async Task AScoreOutsideOneToFive_IsRefused(int score)
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (_, dog) = await OwnerWithDogAsync();
        var (reviewer, _) = await factory.RegisterAsync(UserRole.Community);
        using var client = reviewer;

        using var response = await client.PostAsJsonAsync("/api/reviews", Scores(dog.Id, score));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task AnAnonymousCaller_CannotPost_ButCanRead()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (_, dog) = await OwnerWithDogAsync();
        using var anonymous = factory.CreateClient();

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await anonymous.PostAsJsonAsync("/api/reviews", Scores(dog.Id, 3))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync($"/api/reviews?dogId={dog.Id}")).StatusCode);
    }

    [Fact]
    public async Task AnUnknownTarget_IsANotFound()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (reviewer, _) = await factory.RegisterAsync(UserRole.Community);
        using var client = reviewer;

        using var response = await client.PostAsJsonAsync("/api/reviews", Scores(Guid.NewGuid(), 3));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static CreateReviewRequest Scores(Guid dogId, int score) => new()
    {
        DogId = dogId,
        LeashManners = score,
        NoiseControl = score,
        SocialReactivity = score,
        OwnerAttentiveness = score,
        Cleanliness = score
    };

    private async Task<(HttpClient Client, DogResponse Dog)> OwnerWithDogAsync()
    {
        var (client, _) = await factory.RegisterAsync(UserRole.Owner);

        using var owner = await client.PostAsJsonAsync("/api/owners", new OwnerUpsertRequest
        {
            Name = $"Review Probe Owner {Guid.NewGuid():N}"[..24]
        });
        owner.EnsureSuccessStatusCode();

        using var dog = await client.PostAsJsonAsync("/api/dogs", new DogUpsertRequest
        {
            Name = $"Review Probe Dog {Guid.NewGuid():N}"[..20],
            Breed = "Test Hound"
        });
        dog.EnsureSuccessStatusCode();

        return (client, (await dog.Content.ReadFromJsonAsync<DogResponse>())!);
    }
}
