using System.Net;
using DoggoDex.Shared.Photos;
using DoggoDex.Web.Api;
using DoggoDex.Web.Tests.Testing;
using Microsoft.AspNetCore.Http;

namespace DoggoDex.Web.Tests.Api;

/// <summary>
/// How <see cref="HttpPhotoApi"/> maps <c>PhotosController</c>'s answers. Every photo refusal means something
/// different to the person who sees it — "that is a WebP", "wait a minute", "you have ten already" — so the mapping
/// is the whole client; 401 is not a refusal but a sign-in, and is tested as such.
/// </summary>
public class HttpPhotoApiTests
{
    private static readonly Guid PhotoId = Guid.Parse("66666666-6666-6666-6666-666666666666");

    private static readonly Guid DogId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    [Fact]
    public async Task Upload_PostsTheFileToPhotos_AndReadsTheIdAndUrl()
    {
        var client = StubHttp.Client(
            StubHttp.Json(HttpStatusCode.Created, new PhotoResponse { Id = PhotoId, Url = "https://api.test/p.png" }),
            out var stub);

        var outcome = await new HttpPhotoApi(client).UploadAsync(File());

        Assert.Equal(PhotoOutcomeStatus.Uploaded, outcome.Status);
        Assert.Equal(PhotoId, outcome.Value?.Id);
        Assert.Equal("https://api.test/p.png", outcome.Value?.Url);

        var request = Assert.Single(stub.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("/api/photos", request.Uri?.AbsolutePath);
        Assert.Contains("name=file", request.Body ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public async Task AttachToOwner_PutsThePhotoIdToTheOwnersPath()
    {
        var client = StubHttp.Client(new HttpResponseMessage(HttpStatusCode.NoContent), out var stub);

        var outcome = await new HttpPhotoApi(client).AttachToOwnerAsync(PhotoId);

        Assert.Equal(PhotoOutcomeStatus.Attached, outcome.Status);
        Assert.True(outcome.IsSuccess);

        var request = Assert.Single(stub.Requests);
        Assert.Equal(HttpMethod.Put, request.Method);
        Assert.Equal("/api/photos/attach/owner", request.Uri?.AbsolutePath);
        Assert.Contains(PhotoId.ToString(), request.Body ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public async Task AttachToDog_PutsToTheDogsPath()
    {
        var client = StubHttp.Client(new HttpResponseMessage(HttpStatusCode.NoContent), out var stub);

        await new HttpPhotoApi(client).AttachToDogAsync(DogId, PhotoId);

        Assert.Equal($"/api/photos/attach/dog/{DogId}", Assert.Single(stub.Requests).Uri?.AbsolutePath);
    }

    [Fact]
    public async Task AttachToEstablishment_PutsToTheBusinessPath()
    {
        var client = StubHttp.Client(new HttpResponseMessage(HttpStatusCode.NoContent), out var stub);

        await new HttpPhotoApi(client).AttachToEstablishmentAsync(PhotoId);

        Assert.Equal("/api/photos/attach/establishment", Assert.Single(stub.Requests).Uri?.AbsolutePath);
    }

    [Fact]
    public async Task RemoveFromDog_SendsADelete_ToTheSamePath()
    {
        var client = StubHttp.Client(new HttpResponseMessage(HttpStatusCode.NoContent), out var stub);

        var outcome = await new HttpPhotoApi(client).RemoveFromDogAsync(DogId);

        Assert.Equal(PhotoOutcomeStatus.Removed, outcome.Status);

        var request = Assert.Single(stub.Requests);
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.Equal($"/api/photos/attach/dog/{DogId}", request.Uri?.AbsolutePath);
    }

    [Fact]
    public async Task RemoveFromOwner_AndFromEstablishment_SendDeletes()
    {
        var client = StubHttp.Client(new HttpResponseMessage(HttpStatusCode.NoContent), out var stub);
        var photos = new HttpPhotoApi(client);

        await photos.RemoveFromOwnerAsync();
        await photos.RemoveFromEstablishmentAsync();

        Assert.Equal(
            ["/api/photos/attach/owner", "/api/photos/attach/establishment"],
            stub.Requests.Select(request => request.Uri?.AbsolutePath));
        Assert.All(stub.Requests, request => Assert.Equal(HttpMethod.Delete, request.Method));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, PhotoOutcomeStatus.Rejected)]
    [InlineData(HttpStatusCode.UnsupportedMediaType, PhotoOutcomeStatus.Unsupported)]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, PhotoOutcomeStatus.TooLarge)]
    [InlineData(HttpStatusCode.Conflict, PhotoOutcomeStatus.TooMany)]
    [InlineData(HttpStatusCode.Forbidden, PhotoOutcomeStatus.Forbidden)]
    [InlineData(HttpStatusCode.NotFound, PhotoOutcomeStatus.NotFound)]
    [InlineData(HttpStatusCode.TooManyRequests, PhotoOutcomeStatus.RateLimited)]
    [InlineData(HttpStatusCode.InternalServerError, PhotoOutcomeStatus.Unavailable)]
    public async Task EveryRefusal_KeepsItsMeaning(HttpStatusCode status, PhotoOutcomeStatus expected)
    {
        var client = StubHttp.Client(StubHttp.Problem(status, "Nope."));

        var outcome = await new HttpPhotoApi(client).UploadAsync(File());

        Assert.Equal(expected, outcome.Status);
        Assert.False(outcome.IsSuccess);
    }

    [Fact]
    public async Task ARefusal_KeepsTheApisOwnExplanation()
    {
        var client = StubHttp.Client(StubHttp.Problem(
            HttpStatusCode.Conflict,
            "Too many photos.",
            "Each account may store up to 10 photos. Remove one before uploading another."));

        var outcome = await new HttpPhotoApi(client).UploadAsync(File());

        Assert.Equal(
            "Each account may store up to 10 photos. Remove one before uploading another.",
            outcome.Message);
    }

    [Fact]
    public async Task A401_IsASignIn_NotAPhotoProblem()
    {
        // Signing in again is the only thing that helps, so the page is sent to /login rather than told the photo
        // was refused — the same contract as the owner and dog clients.
        var client = StubHttp.Client(new HttpResponseMessage(HttpStatusCode.Unauthorized));
        var photos = new HttpPhotoApi(client);

        await Assert.ThrowsAsync<SignInRequiredException>(() => photos.UploadAsync(File()));
        await Assert.ThrowsAsync<SignInRequiredException>(() => photos.AttachToOwnerAsync(PhotoId));
        await Assert.ThrowsAsync<SignInRequiredException>(() => photos.RemoveFromOwnerAsync());
    }

    [Fact]
    public async Task AnEmptyUploadAnswer_IsUnavailable_RatherThanAPhotoWithNoId()
    {
        var client = StubHttp.Client(StubHttp.Json(HttpStatusCode.Created));

        var outcome = await new HttpPhotoApi(client).UploadAsync(File());

        Assert.Equal(PhotoOutcomeStatus.Unavailable, outcome.Status);
        Assert.Null(outcome.Value);
    }

    /// <summary>A 16-byte file, typed as a browser would type it when the input's <c>accept</c> was honoured.</summary>
    private static IFormFile File() => new TestFile(FakePhotoApi.PngBytes(16));
}
