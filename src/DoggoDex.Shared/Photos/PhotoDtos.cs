namespace DoggoDex.Shared.Photos;

/// <summary>What <c>POST api/photos</c> answers: the new photo's id and the absolute URL to show it.</summary>
public class PhotoResponse
{
    public Guid Id { get; set; }

    /// <summary>
    /// Absolute — scheme and host included, built from the request the upload arrived on — because the value is
    /// stored on the profile and then rendered by a page that has no idea which host served the image.
    /// </summary>
    public string Url { get; set; } = "";
}

/// <summary>The body of the three <c>PUT api/photos/attach/…</c> calls.</summary>
public class AttachPhotoRequest
{
    /// <summary>The id returned by <c>POST api/photos</c>.</summary>
    public Guid PhotoId { get; set; }
}
