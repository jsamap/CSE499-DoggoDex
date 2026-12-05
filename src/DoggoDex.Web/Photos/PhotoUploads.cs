using DoggoDex.Web.Api;

namespace DoggoDex.Web.Photos;

/// <summary>
/// The one sequence every photo-bearing editor runs: save the details, store the chosen file, attach it to the
/// profile that was just saved — shared by the owner, dog and establishment forms so all three behave the same.
/// </summary>
public static class PhotoUploads
{
    /// <summary>Matches <c>PhotosController.MaxBytes</c>: photos are 2 MB at most.</summary>
    public const int MaxBytes = 2 * 1024 * 1024;

    /// <summary>The <c>multipart/form-data</c> field the pages' file inputs use.</summary>
    public const string FieldName = "Photo";

    /// <summary>
    /// Uploads <paramref name="file"/> and hands its id to <paramref name="attach"/>, or answers <c>null</c> when the
    /// form carried no file at all — which is the normal case, because a photo is optional and a browser sends an
    /// empty part for an untouched file input.
    /// </summary>
    /// <param name="photos">The photo client.</param>
    /// <param name="file">The posted file, if any.</param>
    /// <param name="attach">
    /// The call that points the profile at the new photo — <see cref="IPhotoApi.AttachToOwnerAsync"/>,
    /// <see cref="IPhotoApi.AttachToDogAsync"/> or <see cref="IPhotoApi.AttachToEstablishmentAsync"/>.
    /// </param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    public static async Task<PhotoOutcome?> UploadAndAttachAsync(
        IPhotoApi photos,
        IFormFile? file,
        Func<Guid, Task<PhotoOutcome>> attach,
        CancellationToken cancellationToken = default)
    {
        if (file is null || file.Length == 0)
        {
            return null;
        }

        // Checked before the upload: the API answers 400 for an oversized file, which a page cannot tell apart
        // from a damaged one, and 2 MB is not worth the round trip.
        if (file.Length > MaxBytes)
        {
            return new PhotoOutcome(
                PhotoOutcomeStatus.TooLarge,
                Message: "That photo is larger than 2 MB. Choose a smaller one.");
        }

        var upload = await photos.UploadAsync(file, cancellationToken);

        if (upload.Status != PhotoOutcomeStatus.Uploaded || upload.Value is null)
        {
            return upload;
        }

        // A failed attach leaves the bytes stored with nothing pointing at them. There is no way to undo that from
        // here: the API has no DELETE api/photos/{id}, and DELETE api/photos/attach/… would delete the photo the
        // profile still shows — the one being replaced. The orphan counts against the ten-photo cap until it is
        // cleaned up; docs/OPEN-ISSUES.md records the endpoint that would close this.
        return await attach(upload.Value.Id);
    }

    /// <summary>
    /// The sentence to show for a refused photo. The API's own message wins when it sent one — it names the rule
    /// that was broken ("Each account may store up to 10 photos…") — and the fallbacks cover a request that never
    /// reached it.
    /// </summary>
    public static string MessageFor(PhotoOutcome outcome) => outcome.Message is { Length: > 0 } message
        ? message
        : outcome.Status switch
        {
            PhotoOutcomeStatus.Rejected => "That file could not be read as a photo.",
            PhotoOutcomeStatus.Unsupported => "Photos have to be a JPEG or a PNG.",
            PhotoOutcomeStatus.TooLarge => "That photo is larger than 2 MB.",
            PhotoOutcomeStatus.TooMany => "This account already stores ten photos, so remove one first.",
            PhotoOutcomeStatus.Forbidden => "That photo belongs to another account.",
            PhotoOutcomeStatus.NotFound => "That photo is no longer there. Choose it again.",
            PhotoOutcomeStatus.RateLimited => "Too many uploads just now. Wait a minute, then try again.",
            _ => "The photo could not be saved. Try again."
        };
}
