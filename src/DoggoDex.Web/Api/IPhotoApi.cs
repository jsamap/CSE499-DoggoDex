using DoggoDex.Shared.Photos;

namespace DoggoDex.Web.Api;

/// <summary>
/// The profile-photo endpoints (<c>PhotosController</c>, DOG-15), expressed as the six things a page does with a
/// photo: store one, attach it to the profile being edited, or take it away again.
/// </summary>
/// <remarks>
/// <para>
/// The contract is the one merged on main, and it is worth naming because half of it is surprising:
/// </para>
/// <list type="bullet">
/// <item><c>POST api/photos</c> — one <c>multipart/form-data</c> field named <c>file</c>. Answers <b>201</b> with
/// <c>{ id, url }</c>. The type is decided from the file's magic bytes, never from its name or its
/// <c>Content-Type</c>: a JPEG or a PNG is stored, a WebP is refused with <b>415</b>, anything else with
/// <b>415</b> too, and a damaged image with <b>400</b>.</item>
/// <item><b>2 MB</b> per photo and <b>10 photos per account</b>. An oversized file is <b>400</b> when it reaches
/// the action, and <b>413</b> when the request itself is over the endpoint's size limit; a full account is
/// <b>409</b>; too many uploads in a minute is <b>429</b>.</item>
/// <item><c>PUT api/photos/attach/{owner|dog/{dogId}|establishment}</c> with <c>{ photoId }</c> — answers
/// <b>204</b>. <c>404</c> when there is no profile yet or the photo is gone, <c>403</c> when the photo (or the dog)
/// belongs to somebody else.</item>
/// <item><c>DELETE</c> on the same three paths — answers <b>204</b>, and deletes the stored bytes as well as the
/// link on the profile.</item>
/// </list>
/// <para>
/// A <b>401</b> is not an outcome: it is <see cref="SignInRequiredException"/>, which ends the page with a trip to
/// /login — exactly like the owner, dog and establishment clients.
/// </para>
/// </remarks>
public interface IPhotoApi
{
    /// <summary>
    /// Stores one photo for the signed-in account and answers its id and absolute URL, or why it was refused.
    /// </summary>
    /// <remarks>
    /// The size is checked here first (<see cref="PhotoUploads.MaxBytes"/>), so an oversized file never travels:
    /// the API would answer 400 for it, which the UI could not tell apart from a damaged one.
    /// </remarks>
    Task<PhotoOutcome> UploadAsync(IFormFile file, CancellationToken cancellationToken = default);

    /// <summary>Attaches <paramref name="photoId"/> to the signed-in Owner's own profile.</summary>
    Task<PhotoOutcome> AttachToOwnerAsync(Guid photoId, CancellationToken cancellationToken = default);

    /// <summary>Attaches <paramref name="photoId"/> to one of the signed-in Owner's dogs.</summary>
    Task<PhotoOutcome> AttachToDogAsync(Guid dogId, Guid photoId, CancellationToken cancellationToken = default);

    /// <summary>Attaches <paramref name="photoId"/> to the signed-in business's own page.</summary>
    Task<PhotoOutcome> AttachToEstablishmentAsync(Guid photoId, CancellationToken cancellationToken = default);

    /// <summary>Removes — and deletes — the photo on the signed-in Owner's own profile.</summary>
    Task<PhotoOutcome> RemoveFromOwnerAsync(CancellationToken cancellationToken = default);

    /// <summary>Removes — and deletes — the photo on one of the signed-in Owner's dogs.</summary>
    Task<PhotoOutcome> RemoveFromDogAsync(Guid dogId, CancellationToken cancellationToken = default);

    /// <summary>Removes — and deletes — the photo on the signed-in business's own page.</summary>
    Task<PhotoOutcome> RemoveFromEstablishmentAsync(CancellationToken cancellationToken = default);
}

/// <summary>How one photo call ended, in the terms the field on the page has to explain.</summary>
public enum PhotoOutcomeStatus
{
    /// <summary>201 — stored. <see cref="PhotoOutcome.Value"/> carries the id and URL.</summary>
    Uploaded,

    /// <summary>204 — the photo is now the profile's photo.</summary>
    Attached,

    /// <summary>204 — the photo was taken off the profile and its bytes deleted.</summary>
    Removed,

    /// <summary>400 — the API could not read the file as an image (or was handed nothing at all).</summary>
    Rejected,

    /// <summary>415 — a WebP, or a file that is not a JPEG or a PNG.</summary>
    Unsupported,

    /// <summary>413 — the request was larger than the endpoint accepts.</summary>
    TooLarge,

    /// <summary>409 — this account already stores ten photos.</summary>
    TooMany,

    /// <summary>403 — the photo, or the dog, belongs to another account.</summary>
    Forbidden,

    /// <summary>404 — no profile yet, or that photo is gone.</summary>
    NotFound,

    /// <summary>429 — too many uploads in the last minute.</summary>
    RateLimited,

    /// <summary>5xx, an unreadable body, or no answer at all.</summary>
    Unavailable
}

/// <summary>
/// The result of one photo call: a status the page can switch on, the stored photo when there is one, and the
/// API's own explanation when it gave one.
/// </summary>
/// <remarks>
/// The shape is <see cref="AccountOutcome{T}"/>'s, deliberately — a status plus a message — but the statuses are
/// its own, because "the file is a WebP", "there are ten photos already" and "wait a minute" are answers the
/// owner/dog statuses have no word for.
/// </remarks>
public sealed record PhotoOutcome(
    PhotoOutcomeStatus Status,
    PhotoResponse? Value = null,
    string? Message = null)
{
    public bool IsSuccess => Status is PhotoOutcomeStatus.Uploaded or PhotoOutcomeStatus.Attached or PhotoOutcomeStatus.Removed;
}
