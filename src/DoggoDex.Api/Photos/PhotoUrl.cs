namespace DoggoDex.Api.Photos;

/// <summary>Configuration for the photo endpoints, under <c>Photos</c> in appsettings or the environment.</summary>
public class PhotoOptions
{
    public const string SectionName = "Photos";

    /// <summary>
    /// The public origin photos should be addressed by, e.g. <c>https://doggodex-api.onrender.com</c>. Optional:
    /// when it is empty the request's own scheme and host are used, which is correct behind Render's proxy
    /// because the forwarded headers are applied before anything here reads them. Set it when the API is reached
    /// through a different public name than the one it sees.
    /// </summary>
    public string? PublicBaseUrl { get; set; }
}

/// <summary>
/// Builds and recognises the absolute URLs stored in <c>ProfilePhotoUrl</c>.
/// </summary>
/// <remarks>
/// The stored value is always absolute (<c>https://host/api/photos/{id}</c>) rather than a relative path: the
/// column is read by the web app, by the API's own public profile endpoints and by any future consumer, none of
/// which share a base address with the API. A relative value would resolve against whichever of those rendered
/// it — a broken image at best, a request to the wrong host at worst.
/// </remarks>
public static class PhotoUrl
{
    /// <summary>The API path a stored photo is served from. <see cref="Controllers.PhotosController"/> maps it.</summary>
    public const string Prefix = "/api/photos";

    /// <summary>
    /// The absolute URL for a photo, from the request's public scheme and host (or the configured override).
    /// </summary>
    public static string Build(HttpRequest request, PhotoOptions options, Guid id) =>
        $"{Origin(request, options)}{Prefix}/{id:D}";

    /// <summary>
    /// Whether <paramref name="url"/> may be stored as a profile photo: blank is fine (no photo), and anything
    /// else must be an absolute URL on <b>this</b> API's origin pointing at <c>/api/photos/{guid}</c>.
    /// </summary>
    /// <remarks>
    /// This is what keeps an arbitrary third-party URL — an image host, a tracking pixel, a <c>javascript:</c>
    /// payload — out of a field the pages render into <c>&lt;img src&gt;</c>.
    /// </remarks>
    public static bool IsOurs(string? url, HttpRequest request, PhotoOptions options) =>
        string.IsNullOrWhiteSpace(url) || TryParse(url, request, options, out _);

    /// <summary>Reads the photo id out of a stored URL, without caring which host it names.</summary>
    /// <remarks>
    /// Used when replacing or clearing a photo: the row to delete is identified by the id in the old URL. A URL
    /// that is not one of ours simply answers false, and nothing is deleted — it belongs to nobody here.
    /// </remarks>
    public static bool TryGetId(string? url, out Guid id)
    {
        id = default;

        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
        {
            return false;
        }

        var prefix = Prefix + "/";

        if (!uri.AbsolutePath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var tail = uri.AbsolutePath[prefix.Length..];

        return !tail.Contains('/') && Guid.TryParse(tail, out id);
    }

    /// <summary>The origin this API is reached by: the configured override, or the request's own scheme and host.</summary>
    public static string Origin(HttpRequest request, PhotoOptions options) =>
        string.IsNullOrWhiteSpace(options.PublicBaseUrl)
            ? $"{request.Scheme}://{request.Host}{request.PathBase}"
            : options.PublicBaseUrl.Trim().TrimEnd('/');

    /// <summary>Parses an absolute URL on this API's origin whose path is exactly <c>/api/photos/{guid}</c>.</summary>
    private static bool TryParse(string url, HttpRequest request, PhotoOptions options, out Guid id)
    {
        id = default;

        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        {
            return false;
        }

        if (!string.Equals(uri.Authority, new Uri(Origin(request, options)).Authority, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var prefix = new Uri(Origin(request, options)).AbsolutePath.TrimEnd('/') + Prefix + "/";

        if (!uri.AbsolutePath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var tail = uri.AbsolutePath[prefix.Length..];

        return !tail.Contains('/') && Guid.TryParse(tail, out id);
    }
}
