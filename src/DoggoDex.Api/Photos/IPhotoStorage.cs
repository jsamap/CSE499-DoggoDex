using Microsoft.EntityFrameworkCore;

namespace DoggoDex.Api.Photos;

/// <summary>One stored photo, as the storage layer hands it back.</summary>
public sealed record StoredPhoto(
    Guid Id,
    string ContentType,
    byte[] Data,
    long SizeBytes,
    Guid UploadedByUserId,
    DateTime CreatedAt);

/// <summary>
/// Where uploaded photos live. The three operations the API needs — save, fetch, delete — and nothing else, so a
/// different store can be dropped in later without touching the controller.
/// </summary>
/// <remarks>
/// <see cref="CountForUserAsync"/> is part of the contract rather than a query in the controller because the
/// per-user cap is what stops one account filling the database; a store that cannot count cannot enforce it.
/// </remarks>
public interface IPhotoStorage
{
    Task<StoredPhoto> SaveAsync(
        string contentType,
        byte[] data,
        Guid uploadedByUserId,
        CancellationToken cancellationToken = default);

    /// <summary>The photo, or null when no such row exists.</summary>
    Task<StoredPhoto?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>How many photos <paramref name="uploadedByUserId"/> has stored, for the per-user cap.</summary>
    Task<int> CountForUserAsync(Guid uploadedByUserId, CancellationToken cancellationToken = default);

    /// <summary>True when a row was removed, false when there was nothing to remove.</summary>
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}

/// <summary>
/// Photos in PostgreSQL, behind <see cref="IPhotoStorage"/>. The choice is not an accident of convenience:
/// Render's free web services have an ephemeral filesystem, so a file saved to the container disappears at the
/// next deploy and every profile pointing at it breaks. The database already survives deploys and is already
/// backed by the connection string the app needs anyway.
/// </summary>
/// <remarks>
/// The trade-off is size: the free database is 1 GB, and photos are capped at 2 MB each and 10 per account, so
/// the space is bounded and counted rather than unbounded. <c>docs/DEPLOYMENT.md</c> records the arithmetic.
/// </remarks>
public sealed class DatabasePhotoStorage(Infrastructure.AppDbContext db) : IPhotoStorage
{
    public async Task<StoredPhoto> SaveAsync(
        string contentType,
        byte[] data,
        Guid uploadedByUserId,
        CancellationToken cancellationToken = default)
    {
        var photo = new ProfilePhoto
        {
            ContentType = contentType,
            Data = data,
            SizeBytes = data.LongLength,
            UploadedByUserId = uploadedByUserId,
            CreatedAt = DateTime.UtcNow
        };

        db.Photos.Add(photo);
        await db.SaveChangesAsync(cancellationToken);

        return ToStored(photo);
    }

    public async Task<StoredPhoto?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var photo = await db.Photos
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);

        return photo is null ? null : ToStored(photo);
    }

    public Task<int> CountForUserAsync(Guid uploadedByUserId, CancellationToken cancellationToken = default) =>
        db.Photos.CountAsync(photo => photo.UploadedByUserId == uploadedByUserId, cancellationToken);

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var photo = await db.Photos
            .FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);

        if (photo is null)
        {
            return false;
        }

        db.Photos.Remove(photo);
        await db.SaveChangesAsync(cancellationToken);

        return true;
    }

    private static StoredPhoto ToStored(ProfilePhoto photo) => new(
        photo.Id,
        photo.ContentType,
        photo.Data,
        photo.SizeBytes,
        photo.UploadedByUserId,
        photo.CreatedAt);
}
