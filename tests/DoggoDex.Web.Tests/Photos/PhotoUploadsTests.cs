using DoggoDex.Web.Api;
using DoggoDex.Web.Photos;
using DoggoDex.Web.Tests.Testing;
using Microsoft.AspNetCore.Http;

namespace DoggoDex.Web.Tests.Photos;

/// <summary>
/// The sequence every photo-bearing editor runs: save the details, store the file, attach it. The interesting cases
/// are the ones that must <i>not</i> reach the API — an untouched input, and a file the page can already tell is too
/// large — and what a page is told when the API refuses either half.
/// </summary>
public class PhotoUploadsTests
{
    [Fact]
    public async Task NoFile_SkipsTheUploadAndTheAttach()
    {
        var photos = new FakePhotoApi();
        var attached = new List<Guid>();

        var outcome = await PhotoUploads.UploadAndAttachAsync(
            photos,
            file: null,
            photoId =>
            {
                attached.Add(photoId);

                return Task.FromResult(new PhotoOutcome(PhotoOutcomeStatus.Attached));
            });

        // null means "there was nothing to do" — not "it failed", so the page shows no message at all.
        Assert.Null(outcome);
        Assert.Empty(photos.Uploads);
        Assert.Empty(attached);
    }

    [Fact]
    public async Task AnEmptyFile_IsAnUntouchedInput_RatherThanAnUpload()
    {
        var photos = new FakePhotoApi();

        var outcome = await PhotoUploads.UploadAndAttachAsync(
            photos,
            File(length: 0),
            _ => throw new InvalidOperationException("An untouched input must not be attached."));

        Assert.Null(outcome);
        Assert.Empty(photos.Uploads);
    }

    [Fact]
    public async Task AnOversizedFile_IsRefusedBeforeItTravels()
    {
        var photos = new FakePhotoApi();

        var outcome = await PhotoUploads.UploadAndAttachAsync(
            photos,
            File(length: PhotoUploads.MaxBytes + 1),
            _ => throw new InvalidOperationException("An oversized file must not be attached."));

        Assert.Equal(PhotoOutcomeStatus.TooLarge, outcome?.Status);
        Assert.Contains("2 MB", outcome?.Message ?? "", StringComparison.Ordinal);
        Assert.Empty(photos.Uploads);
    }

    [Fact]
    public async Task AFileTheApiStores_IsAttachedWithTheStoredId()
    {
        var photos = new FakePhotoApi();
        Guid? attached = null;

        var outcome = await PhotoUploads.UploadAndAttachAsync(
            photos,
            File(),
            photoId =>
            {
                attached = photoId;

                return Task.FromResult(new PhotoOutcome(PhotoOutcomeStatus.Attached));
            });

        Assert.Equal(PhotoOutcomeStatus.Attached, outcome?.Status);
        Assert.Equal(FakePhotoApi.UploadedId, attached);
        Assert.Equal(16, Assert.Single(photos.Uploads).Length);
    }

    [Fact]
    public async Task ARefusedUpload_IsNotAttached()
    {
        var photos = new FakePhotoApi
        {
            UploadResult = new PhotoOutcome(PhotoOutcomeStatus.TooMany, Message: "Ten photos already.")
        };

        var outcome = await PhotoUploads.UploadAndAttachAsync(
            photos,
            File(),
            _ => throw new InvalidOperationException("A photo that was not stored must not be attached."));

        Assert.Equal(PhotoOutcomeStatus.TooMany, outcome?.Status);
        Assert.Equal("Ten photos already.", outcome?.Message);
    }

    [Fact]
    public async Task AnAttachThatFails_IsReported()
    {
        var photos = new FakePhotoApi
        {
            AttachResult = new PhotoOutcome(PhotoOutcomeStatus.Forbidden, Message: "That photo is not yours.")
        };

        var outcome = await PhotoUploads.UploadAndAttachAsync(
            photos,
            File(),
            photoId => photos.AttachToDogAsync(Guid.NewGuid(), photoId));

        // The bytes are stored but the profile never points at them; the page has to say the photo was not kept.
        Assert.Equal(PhotoOutcomeStatus.Forbidden, outcome?.Status);
        Assert.False(outcome!.IsSuccess);
        Assert.Single(photos.DogAttaches);
    }

    [Theory]
    [InlineData(PhotoOutcomeStatus.Rejected, "read as a photo")]
    [InlineData(PhotoOutcomeStatus.Unsupported, "JPEG or a PNG")]
    [InlineData(PhotoOutcomeStatus.TooLarge, "2 MB")]
    [InlineData(PhotoOutcomeStatus.TooMany, "ten photos")]
    [InlineData(PhotoOutcomeStatus.Forbidden, "another account")]
    [InlineData(PhotoOutcomeStatus.NotFound, "no longer there")]
    [InlineData(PhotoOutcomeStatus.RateLimited, "Wait a minute")]
    [InlineData(PhotoOutcomeStatus.Unavailable, "could not be saved")]
    public void ARefusalWithoutTheApisOwnWords_GetsASentenceOfItsOwn(
        PhotoOutcomeStatus status,
        string expected)
    {
        // The fallbacks matter because the API is not always reachable (5xx, no answer at all) and a page must still
        // say something a person can act on rather than printing a status code.
        Assert.Contains(expected, PhotoUploads.MessageFor(new PhotoOutcome(status)), StringComparison.Ordinal);
    }

    [Fact]
    public void TheApisOwnWords_Win()
    {
        // It names the rule that was broken ("Each account may store up to 10 photos…"), which is better than any
        // sentence the page could invent.
        var message = PhotoUploads.MessageFor(
            new PhotoOutcome(PhotoOutcomeStatus.TooMany, Message: "Each account may store up to 10 photos."));

        Assert.Equal("Each account may store up to 10 photos.", message);
    }

    private static IFormFile File(int length = 16) =>
        new FormFile(new MemoryStream(FakePhotoApi.PngBytes(length)), 0, length, PhotoUploads.FieldName, "photo.png");
}
