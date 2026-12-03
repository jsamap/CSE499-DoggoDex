namespace DoggoDex.Api.Photos;

/// <summary>
/// One stored photo. Rows live in PostgreSQL rather than on disk because Render's free web services have an
/// ephemeral filesystem: anything written to the container is gone at the next deploy or restart, and the
/// profile that points at it would then show a broken image forever.
/// </summary>
/// <remarks>
/// The bytes are postage-stamp sized (2 MB maximum, enforced on upload) and served straight out of the row by
/// <see cref="DatabasePhotoStorage"/>. If a future sprint moves to object storage, only an <see cref="IPhotoStorage"/>
/// implementation changes: nothing else in the API knows where a photo lives.
/// </remarks>
public class ProfilePhoto
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>The detected type, never the one the browser claimed: <c>image/jpeg</c> or <c>image/png</c>.</summary>
    public string ContentType { get; set; } = string.Empty;

    public byte[] Data { get; set; } = [];

    /// <summary>Length of <see cref="Data"/>, kept as a column so the per-user cap can be reasoned about in SQL.</summary>
    public long SizeBytes { get; set; }

    /// <summary>Who uploaded it. Only this account may attach or delete it (the attach endpoints check).</summary>
    public Guid UploadedByUserId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
