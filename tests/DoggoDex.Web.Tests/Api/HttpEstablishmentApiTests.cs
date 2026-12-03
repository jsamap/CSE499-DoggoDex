using System.Net;
using DoggoDex.Shared.Establishments;
using DoggoDex.Web.Api;
using DoggoDex.Web.Tests.Testing;

namespace DoggoDex.Web.Tests.Api;

/// <summary>
/// How <see cref="HttpEstablishmentApi"/> turns <c>EstablishmentsController</c>'s answers into what the pages
/// render: a profile, the API's own message, or the sign-in redirect. The status codes are the contract — the
/// controller is merged on main and is not this branch's to change.
/// </summary>
public class HttpEstablishmentApiTests
{
    private static readonly EstablishmentResponse Cafe = new()
    {
        Id = Guid.Parse("44444444-4444-4444-4444-444444444444"),
        UserId = Guid.Parse("55555555-5555-5555-5555-555555555555"),
        Name = "Barking Lot Café",
        PetPolicy = "Dogs welcome on the terrace.",
        PerksDescription = "A free pup cup."
    };

    [Fact]
    public async Task GetMine_ReadsMe()
    {
        var client = StubHttp.Client(StubHttp.Json(HttpStatusCode.OK, Cafe), out var stub);

        var outcome = await new HttpEstablishmentApi(client).GetMineAsync();

        Assert.Equal(AccountOutcomeStatus.Saved, outcome.Status);
        Assert.Equal("Barking Lot Café", outcome.Value?.Name);

        var request = Assert.Single(stub.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("/api/establishments/me", request.Uri?.AbsolutePath);
    }

    [Fact]
    public async Task GetMine_OnA404_IsTheNormalFirstVisitState()
    {
        // The controller answers NotFound() with no body on purpose; the client must survive the empty body.
        var client = StubHttp.Client(new HttpResponseMessage(HttpStatusCode.NotFound));

        var outcome = await new HttpEstablishmentApi(client).GetMineAsync();

        Assert.Equal(AccountOutcomeStatus.NotFound, outcome.Status);
        Assert.Null(outcome.Value);
    }

    [Fact]
    public async Task Get_ReadsThePublicProfileById()
    {
        var client = StubHttp.Client(StubHttp.Json(HttpStatusCode.OK, Cafe), out var stub);

        var outcome = await new HttpEstablishmentApi(client).GetAsync(Cafe.Id);

        Assert.Equal(AccountOutcomeStatus.Saved, outcome.Status);

        var request = Assert.Single(stub.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal($"/api/establishments/{Cafe.Id}", request.Uri?.AbsolutePath);
    }

    [Fact]
    public async Task Create_PostsTheProfile_AndReadsTheCreatedAnswer()
    {
        var client = StubHttp.Client(StubHttp.Json(HttpStatusCode.Created, Cafe), out var stub);

        var outcome = await new HttpEstablishmentApi(client).CreateAsync(new EstablishmentUpsertRequest
        {
            Name = "Barking Lot Café",
            PetPolicy = "Dogs welcome on the terrace.",
            PerksDescription = "A free pup cup."
        });

        Assert.Equal(AccountOutcomeStatus.Saved, outcome.Status);
        Assert.Equal(Cafe.Id, outcome.Value?.Id);

        var request = Assert.Single(stub.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("/api/establishments", request.Uri?.AbsolutePath);

        // The body is JSON, so the é arrives JSON-escaped (\u00E9) and the name is asserted only up to it.
        Assert.Contains("Barking Lot Caf", request.Body ?? "", StringComparison.Ordinal);
        Assert.Contains("Dogs welcome on the terrace.", request.Body ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Update_PutsToMe()
    {
        var client = StubHttp.Client(StubHttp.Json(HttpStatusCode.OK, Cafe), out var stub);

        await new HttpEstablishmentApi(client).UpdateAsync(new EstablishmentUpsertRequest { Name = "The Barking Lot" });

        var request = Assert.Single(stub.Requests);
        Assert.Equal(HttpMethod.Put, request.Method);
        Assert.Equal("/api/establishments/me", request.Uri?.AbsolutePath);
    }

    [Fact]
    public async Task AConflict_KeepsTheApisMessage()
    {
        var client = StubHttp.Client(StubHttp.Problem(
            HttpStatusCode.Conflict,
            "You already have an establishment profile."));

        var outcome = await new HttpEstablishmentApi(client)
            .CreateAsync(new EstablishmentUpsertRequest { Name = "Barking Lot Café" });

        Assert.Equal(AccountOutcomeStatus.Conflict, outcome.Status);
        Assert.Equal("You already have an establishment profile.", outcome.Message);
    }

    [Fact]
    public async Task ValidationMessages_AreReadPerField()
    {
        // [ApiController] answers 400 for a name past the DTO's 150 characters, with the field named.
        var client = StubHttp.Client(StubHttp.Validation(
            "One or more validation errors occurred.",
            new() { ["Name"] = ["The field Name must be a string or array type with a maximum length of '150'."] }));

        var outcome = await new HttpEstablishmentApi(client)
            .CreateAsync(new EstablishmentUpsertRequest { Name = new string('n', 151) });

        Assert.Equal(AccountOutcomeStatus.Invalid, outcome.Status);
        Assert.Contains("maximum length of '150'", outcome.ErrorFor("name"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A403_IsForbidden_NotASignInProblem()
    {
        // Only a business account may have one; an Owner or Community token gets 403 from the policy.
        var client = StubHttp.Client(new HttpResponseMessage(HttpStatusCode.Forbidden));

        var outcome = await new HttpEstablishmentApi(client).GetMineAsync();

        Assert.Equal(AccountOutcomeStatus.Forbidden, outcome.Status);
    }

    [Fact]
    public async Task A401_AsksForASignIn()
    {
        var client = StubHttp.Client(new HttpResponseMessage(HttpStatusCode.Unauthorized));

        await Assert.ThrowsAsync<SignInRequiredException>(() => new HttpEstablishmentApi(client).GetMineAsync());
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    public async Task AServerError_IsUnavailable(HttpStatusCode status)
    {
        var client = StubHttp.Client(new HttpResponseMessage(status));

        var outcome = await new HttpEstablishmentApi(client).GetAsync(Cafe.Id);

        Assert.Equal(AccountOutcomeStatus.Unavailable, outcome.Status);
    }
}
