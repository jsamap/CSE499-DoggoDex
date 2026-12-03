using DoggoDex.Shared.Photos;
using DoggoDex.Web.Api;
using Microsoft.AspNetCore.Http;

namespace DoggoDex.Web.Tests.Testing;

/// <summary>
/// An <see cref="IPhotoApi"/> that behaves like <c>PhotosController</c> for the one thing a page can get wrong:
/// which call it makes, with which id, in which order — and remembers every one of them.
/// </summary>
/// <remarks>
/// What it does not do is decide anything about the bytes. The type check, the size limit and the ten-photo cap
/// belong to the API (and to <see cref="MockPhotoApi"/>); a page test needs to know that a refusal reaches the
/// field as a sentence, so the outcome is simply what <see cref="UploadResult"/> says it is.
/// </remarks>
internal sealed class FakePhotoApi : IPhotoApi
{
    /// <summary>The id a successful upload answers with.</summary>
    public static readonly Guid UploadedId = Guid.Parse("66666666-6666-6666-6666-666666666666");

    /// <summary>The URL a successful upload answers with — absolute, as the API's own answer is.</summary>
    public const string UploadedUrl = "https://api.example.test/api/photos/66666666-6666-6666-6666-666666666666";

    /// <summary>Every file the page uploaded, with its length, so a test can check the bytes travelled.</summary>
    public List<IFormFile> Uploads { get; } = [];

    /// <summary>Every owner-attach, in order.</summary>
    public List<Guid> OwnerAttaches { get; } = [];

    /// <summary>Every dog-attach as (dog id, photo id).</summary>
    public List<(Guid DogId, Guid PhotoId)> DogAttaches { get; } = [];

    /// <summary>Every establishment-attach, in order.</summary>
    public List<Guid> EstablishmentAttaches { get; } = [];

    /// <summary>How many times the page removed the owner's photo.</summary>
    public int OwnerRemoves { get; private set; }

    /// <summary>Every dog-photo removal, by dog id.</summary>
    public List<Guid> DogRemoves { get; } = [];

    /// <summary>How many times the page removed the business profile's photo.</summary>
    public int EstablishmentRemoves { get; private set; }

    /// <summary>When set, the upload answers this instead of <see cref="UploadedId"/>.</summary>
    public PhotoOutcome? UploadResult { get; set; }

    /// <summary>When set, an attach answers this instead of succeeding.</summary>
    public PhotoOutcome? AttachResult { get; set; }

    /// <summary>When set, a removal answers this instead of succeeding.</summary>
    public PhotoOutcome? RemoveResult { get; set; }

    /// <summary>When set, the next call throws it — the API behind the client being unreachable.</summary>
    public Exception? Throws { get; set; }

    /// <summary>The outcome an upload answers: a stored photo, or whatever <see cref="UploadResult"/> says.</summary>
    public static PhotoOutcome Stored() =>
        new(PhotoOutcomeStatus.Uploaded, new PhotoResponse { Id = UploadedId, Url = UploadedUrl });

    /// <summary>A minimal PNG: the eight magic bytes the API sniffs, and nothing else.</summary>
    public static byte[] PngBytes(int length = 16)
    {
        var bytes = new byte[Math.Max(length, 8)];

        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        signature.CopyTo(bytes, 0);

        return bytes;
    }

    public Task<PhotoOutcome> UploadAsync(IFormFile file, CancellationToken cancellationToken = default)
    {
        Throw();

        Uploads.Add(file);

        return Task.FromResult(UploadResult ?? Stored());
    }

    public Task<PhotoOutcome> AttachToOwnerAsync(Guid photoId, CancellationToken cancellationToken = default)
    {
        Throw();

        OwnerAttaches.Add(photoId);

        return Task.FromResult(AttachResult ?? new PhotoOutcome(PhotoOutcomeStatus.Attached));
    }

    public Task<PhotoOutcome> AttachToDogAsync(
        Guid dogId,
        Guid photoId,
        CancellationToken cancellationToken = default)
    {
        Throw();

        DogAttaches.Add((dogId, photoId));

        return Task.FromResult(AttachResult ?? new PhotoOutcome(PhotoOutcomeStatus.Attached));
    }

    public Task<PhotoOutcome> AttachToEstablishmentAsync(
        Guid photoId,
        CancellationToken cancellationToken = default)
    {
        Throw();

        EstablishmentAttaches.Add(photoId);

        return Task.FromResult(AttachResult ?? new PhotoOutcome(PhotoOutcomeStatus.Attached));
    }

    public Task<PhotoOutcome> RemoveFromOwnerAsync(CancellationToken cancellationToken = default)
    {
        Throw();

        OwnerRemoves++;

        return Task.FromResult(RemoveResult ?? new PhotoOutcome(PhotoOutcomeStatus.Removed));
    }

    public Task<PhotoOutcome> RemoveFromDogAsync(Guid dogId, CancellationToken cancellationToken = default)
    {
        Throw();

        DogRemoves.Add(dogId);

        return Task.FromResult(RemoveResult ?? new PhotoOutcome(PhotoOutcomeStatus.Removed));
    }

    public Task<PhotoOutcome> RemoveFromEstablishmentAsync(CancellationToken cancellationToken = default)
    {
        Throw();

        EstablishmentRemoves++;

        return Task.FromResult(RemoveResult ?? new PhotoOutcome(PhotoOutcomeStatus.Removed));
    }

    private void Throw()
    {
        if (Throws is { } exception)
        {
            throw exception;
        }
    }
}
