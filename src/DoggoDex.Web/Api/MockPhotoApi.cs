using DoggoDex.Shared.Photos;

namespace DoggoDex.Web.Api;

/// <summary>
/// In-memory stand-in for <c>PhotosController</c> used when the app runs with mocks (<c>Api:UseMocks</c>).
/// </summary>
/// <remarks>
/// <para>
/// It applies the API's own rules so a page behaves the same against either implementation: the type comes from
/// the magic bytes (JPEG or PNG, everything else refused), the limit is 2 MB, one account may hold ten photos,
/// attaching replaces the photo it supersedes and deletes its bytes, and attaching a photo that is not there is a
/// 404. Nothing is persisted and nothing is served over HTTP.
/// </para>
/// <para>
/// The one thing it cannot copy is <c>GET api/photos/{id}</c>: a mock has no endpoint to serve the bytes from, so
/// the URL it hands back is a <c>data:</c> URI carrying the bytes. That is enough for a preview to appear and for
/// the upload/attach/remove flow to be exercised end to end in a demo — and it is why the CSP's <c>img-src</c>
/// lists <c>data:</c> alongside the API's origin.
/// </para>
/// </remarks>
public sealed class MockPhotoApi : IPhotoApi
{
    /// <summary>Matches <c>PhotosController.MaxBytes</c>.</summary>
    public const int MaxBytes = 2 * 1024 * 1024;

    /// <summary>Matches <c>PhotosController.MaxPhotosPerUser</c>.</summary>
    public const int MaxPhotosPerUser = 10;

    private readonly Lock gate = new();
    private readonly Dictionary<Guid, (string ContentType, byte[] Data)> stored = [];
    private readonly Dictionary<string, Guid> attached = [];

    public async Task<PhotoOutcome> UploadAsync(IFormFile file, CancellationToken cancellationToken = default)
    {
        var bytes = await ReadAsync(file, cancellationToken);

        if (bytes.Length == 0)
        {
            return new PhotoOutcome(PhotoOutcomeStatus.Rejected, Message: "Choose a photo to upload.");
        }

        if (bytes.Length > MaxBytes)
        {
            return new PhotoOutcome(PhotoOutcomeStatus.TooLarge, Message: "Photos must be 2 MB or smaller.");
        }

        var contentType = Sniff(bytes);

        if (contentType is null)
        {
            return new PhotoOutcome(PhotoOutcomeStatus.Unsupported, Message: "Photos must be a JPEG or a PNG.");
        }

        lock (gate)
        {
            if (stored.Count >= MaxPhotosPerUser)
            {
                return new PhotoOutcome(
                    PhotoOutcomeStatus.TooMany,
                    Message: $"Each account may store up to {MaxPhotosPerUser} photos. Remove one before uploading another.");
            }

            var id = Guid.NewGuid();
            stored[id] = (contentType, bytes);

            return new PhotoOutcome(
                PhotoOutcomeStatus.Uploaded,
                new PhotoResponse { Id = id, Url = $"data:{contentType};base64,{Convert.ToBase64String(bytes)}" });
        }
    }

    public Task<PhotoOutcome> AttachToOwnerAsync(Guid photoId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Attach("owner", photoId));

    public Task<PhotoOutcome> AttachToDogAsync(
        Guid dogId,
        Guid photoId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Attach($"dog:{dogId}", photoId));

    public Task<PhotoOutcome> AttachToEstablishmentAsync(
        Guid photoId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Attach("establishment", photoId));

    public Task<PhotoOutcome> RemoveFromOwnerAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Remove("owner"));

    public Task<PhotoOutcome> RemoveFromDogAsync(Guid dogId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Remove($"dog:{dogId}"));

    public Task<PhotoOutcome> RemoveFromEstablishmentAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Remove("establishment"));

    private PhotoOutcome Attach(string target, Guid photoId)
    {
        if (photoId == Guid.Empty)
        {
            return new PhotoOutcome(PhotoOutcomeStatus.Rejected, Message: "Choose a photo.");
        }

        lock (gate)
        {
            if (!stored.ContainsKey(photoId))
            {
                return new PhotoOutcome(PhotoOutcomeStatus.NotFound, Message: "That photo no longer exists.");
            }

            // Replacing a photo deletes the one it supersedes, exactly as the controller does.
            if (attached.TryGetValue(target, out var previous) && previous != photoId)
            {
                stored.Remove(previous);
            }

            attached[target] = photoId;

            return new PhotoOutcome(PhotoOutcomeStatus.Attached);
        }
    }

    private PhotoOutcome Remove(string target)
    {
        lock (gate)
        {
            if (attached.Remove(target, out var photoId))
            {
                stored.Remove(photoId);
            }

            return new PhotoOutcome(PhotoOutcomeStatus.Removed);
        }
    }

    private static async Task<byte[]> ReadAsync(IFormFile file, CancellationToken cancellationToken)
    {
        if (file.Length == 0)
        {
            return [];
        }

        using var buffer = new MemoryStream((int)Math.Min(file.Length, MaxBytes + 1));
        await using var source = file.OpenReadStream();

        await source.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);

        return buffer.ToArray();
    }

    /// <summary>JPEG and PNG, decided from the bytes — never from the name or the declared type.</summary>
    private static string? Sniff(byte[] bytes) => bytes switch
    {
        [0xFF, 0xD8, 0xFF, ..] => "image/jpeg",
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, ..] => "image/png",
        _ => null
    };
}
