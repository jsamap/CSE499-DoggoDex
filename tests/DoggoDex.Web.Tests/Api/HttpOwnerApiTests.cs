using System.Net;
using DoggoDex.Shared.Profiles;
using DoggoDex.Web.Api;
using DoggoDex.Web.Tests.Testing;

namespace DoggoDex.Web.Tests.Api;

/// <summary>
/// How <see cref="HttpOwnerApi"/> turns the API's answers into what the account page renders: a profile, the
/// API's own message, or the sign-in redirect. The status codes are the contract — `OwnersController` is merged
/// and is not this branch's to change.
/// </summary>
public class HttpOwnerApiTests
{
    private static readonly OwnerResponse Ada = new()
    {
        Id = Guid.Parse("11111111-1111-1111-1111-111111111111"),
        UserId = Guid.Parse("22222222-2222-2222-2222-222222222222"),
        Name = "Ada Lovelace",
        Slug = "ada-lovelace",
        ShareableId = "abc123",
        Dogs = []
    };

    [Fact]
    public async Task GetMine_ReadsTheProfile()
    {
        var client = StubHttp.Client(StubHttp.Json(HttpStatusCode.OK, Ada), out var stub);

        var outcome = await new HttpOwnerApi(client).GetMineAsync();

        Assert.Equal(AccountOutcomeStatus.Saved, outcome.Status);
        Assert.Equal("ada-lovelace", outcome.Value?.Slug);
        Assert.Equal(HttpMethod.Get, Assert.Single(stub.Requests).Method);
        Assert.Equal("/api/owners/me", stub.Requests[0].Uri?.AbsolutePath);
    }

    [Fact]
    public async Task GetMine_OnA404_IsTheNormalFirstVisitState()
    {
        var client = StubHttp.Client(new HttpResponseMessage(HttpStatusCode.NotFound));

        var outcome = await new HttpOwnerApi(client).GetMineAsync();

        Assert.Equal(AccountOutcomeStatus.NotFound, outcome.Status);
        Assert.Null(outcome.Value);
    }

    [Fact]
    public async Task Create_PostsTheDetails_AndReadsTheCreatedProfile()
    {
        var client = StubHttp.Client(StubHttp.Json(HttpStatusCode.Created, Ada), out var stub);

        var outcome = await new HttpOwnerApi(client).CreateAsync(new OwnerUpsertRequest { Name = "Ada Lovelace" });

        Assert.Equal(AccountOutcomeStatus.Saved, outcome.Status);

        var request = Assert.Single(stub.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("/api/owners", request.Uri?.AbsolutePath);
        Assert.Contains("Ada Lovelace", request.Body ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Update_PutsToMe()
    {
        var client = StubHttp.Client(StubHttp.Json(HttpStatusCode.OK, Ada), out var stub);

        await new HttpOwnerApi(client).UpdateAsync(new OwnerUpsertRequest { Name = "Ada L." });

        var request = Assert.Single(stub.Requests);
        Assert.Equal(HttpMethod.Put, request.Method);
        Assert.Equal("/api/owners/me", request.Uri?.AbsolutePath);
    }

    [Fact]
    public async Task AConflict_KeepsTheApisMessage()
    {
        var client = StubHttp.Client(StubHttp.Problem(
            HttpStatusCode.Conflict,
            "You already have an owner profile."));

        var outcome = await new HttpOwnerApi(client).CreateAsync(new OwnerUpsertRequest { Name = "Ada" });

        Assert.Equal(AccountOutcomeStatus.Conflict, outcome.Status);
        Assert.Equal("You already have an owner profile.", outcome.Message);
    }

    [Fact]
    public async Task ValidationMessages_AreReadPerField()
    {
        var client = StubHttp.Client(StubHttp.Validation(
            "One or more validation errors occurred.",
            new() { ["Name"] = ["Owner name is required."] }));

        var outcome = await new HttpOwnerApi(client).CreateAsync(new OwnerUpsertRequest());

        Assert.Equal(AccountOutcomeStatus.Invalid, outcome.Status);
        Assert.Equal("Owner name is required.", outcome.ErrorFor("name"));
    }

    [Fact]
    public async Task A403_IsForbidden_NotASignInProblem()
    {
        var client = StubHttp.Client(new HttpResponseMessage(HttpStatusCode.Forbidden));

        var outcome = await new HttpOwnerApi(client).GetMineAsync();

        Assert.Equal(AccountOutcomeStatus.Forbidden, outcome.Status);
    }

    [Fact]
    public async Task A401_AsksForASignIn()
    {
        var client = StubHttp.Client(new HttpResponseMessage(HttpStatusCode.Unauthorized));

        await Assert.ThrowsAsync<SignInRequiredException>(() => new HttpOwnerApi(client).GetMineAsync());
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    public async Task AServerError_IsUnavailable(HttpStatusCode status)
    {
        var client = StubHttp.Client(new HttpResponseMessage(status));

        var outcome = await new HttpOwnerApi(client).GetMineAsync();

        Assert.Equal(AccountOutcomeStatus.Unavailable, outcome.Status);
    }
}
