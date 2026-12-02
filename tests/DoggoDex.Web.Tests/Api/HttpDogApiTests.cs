using System.Net;
using DoggoDex.Shared.Profiles;
using DoggoDex.Web.Api;
using DoggoDex.Web.Tests.Testing;

namespace DoggoDex.Web.Tests.Api;

/// <summary>
/// How <see cref="HttpDogApi"/> maps <c>DogsController</c>'s answers. The interesting ones are 403 (someone
/// else's dog — signing in again would not help) and 400 (the API's "create an owner profile first" rule), which
/// have to reach the page as distinct, explainable states.
/// </summary>
public class HttpDogApiTests
{
    private static readonly Guid DogId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private static readonly DogResponse Sky = new()
    {
        Id = DogId,
        OwnerId = Guid.Parse("11111111-1111-1111-1111-111111111111"),
        Name = "Sky",
        Breed = "Labrador",
        Age = 4,
        Slug = "sky-the-lab",
        ShareableId = "def456",
        Owner = new OwnerSummaryResponse { Id = Guid.Parse("11111111-1111-1111-1111-111111111111"), Name = "Ada" }
    };

    [Fact]
    public async Task Get_ReadsTheDog()
    {
        var client = StubHttp.Client(StubHttp.Json(HttpStatusCode.OK, Sky), out var stub);

        var outcome = await new HttpDogApi(client).GetAsync(DogId);

        Assert.Equal(AccountOutcomeStatus.Saved, outcome.Status);
        Assert.Equal("sky-the-lab", outcome.Value?.Slug);
        Assert.Equal($"/api/dogs/{DogId}", Assert.Single(stub.Requests).Uri?.AbsolutePath);
    }

    [Fact]
    public async Task Create_PostsToDogs()
    {
        var client = StubHttp.Client(StubHttp.Json(HttpStatusCode.Created, Sky), out var stub);

        var outcome = await new HttpDogApi(client).CreateAsync(new DogUpsertRequest { Name = "Sky", Age = 4 });

        Assert.Equal(AccountOutcomeStatus.Saved, outcome.Status);

        var request = Assert.Single(stub.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("/api/dogs", request.Uri?.AbsolutePath);
        Assert.Contains("Sky", request.Body ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Update_PutsToTheDogsId()
    {
        var client = StubHttp.Client(StubHttp.Json(HttpStatusCode.OK, Sky), out var stub);

        await new HttpDogApi(client).UpdateAsync(DogId, new DogUpsertRequest { Name = "Sky II" });

        var request = Assert.Single(stub.Requests);
        Assert.Equal(HttpMethod.Put, request.Method);
        Assert.Equal($"/api/dogs/{DogId}", request.Uri?.AbsolutePath);
    }

    [Fact]
    public async Task Remove_SendsADelete_AndAnswersRemoved()
    {
        var client = StubHttp.Client(new HttpResponseMessage(HttpStatusCode.NoContent), out var stub);

        var outcome = await new HttpDogApi(client).RemoveAsync(DogId);

        Assert.Equal(AccountOutcomeStatus.Removed, outcome.Status);
        Assert.True(outcome.IsSuccess);
        Assert.Equal(HttpMethod.Delete, Assert.Single(stub.Requests).Method);
    }

    [Fact]
    public async Task AMissingOwnerProfile_KeepsTheApisExplanation()
    {
        var client = StubHttp.Client(StubHttp.Problem(
            HttpStatusCode.BadRequest,
            "Create an owner profile before adding a dog."));

        var outcome = await new HttpDogApi(client).CreateAsync(new DogUpsertRequest { Name = "Sky" });

        Assert.Equal(AccountOutcomeStatus.Invalid, outcome.Status);
        Assert.Equal("Create an owner profile before adding a dog.", outcome.Message);
    }

    [Fact]
    public async Task AnAgeOutOfRange_KeepsTheApisExplanation()
    {
        var client = StubHttp.Client(StubHttp.Problem(HttpStatusCode.BadRequest, "Age must be between 0 and 35."));

        var outcome = await new HttpDogApi(client).UpdateAsync(DogId, new DogUpsertRequest { Name = "Sky", Age = 40 });

        Assert.Equal(AccountOutcomeStatus.Invalid, outcome.Status);
        Assert.Equal("Age must be between 0 and 35.", outcome.Message);
    }

    [Fact]
    public async Task SomeoneElsesDog_IsForbidden()
    {
        var client = StubHttp.Client(new HttpResponseMessage(HttpStatusCode.Forbidden));

        var outcome = await new HttpDogApi(client).RemoveAsync(DogId);

        Assert.Equal(AccountOutcomeStatus.Forbidden, outcome.Status);
        Assert.False(outcome.IsSuccess);
    }

    [Fact]
    public async Task AnUnknownDog_IsNotFound()
    {
        var client = StubHttp.Client(new HttpResponseMessage(HttpStatusCode.NotFound));

        var outcome = await new HttpDogApi(client).GetAsync(DogId);

        Assert.Equal(AccountOutcomeStatus.NotFound, outcome.Status);
    }

    [Fact]
    public async Task A401_AsksForASignIn()
    {
        var client = StubHttp.Client(new HttpResponseMessage(HttpStatusCode.Unauthorized));

        await Assert.ThrowsAsync<SignInRequiredException>(
            () => new HttpDogApi(client).CreateAsync(new DogUpsertRequest { Name = "Sky" }));
    }
}
