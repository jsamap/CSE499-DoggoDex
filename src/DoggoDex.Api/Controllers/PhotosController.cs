using DoggoDex.Api.Auth;
using DoggoDex.Api.Infrastructure;
using DoggoDex.Api.Photos;
using DoggoDex.Api.RateLimiting;
using DoggoDex.Shared.Photos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DoggoDex.Api.Controllers;

/// <summary>
/// Profile photos (DOG-15): upload, serve, attach to an owner / dog / business, and remove again.
/// </summary>
/// <remarks>
/// <para>
/// This is our own controller, not one of the shared profile controllers, and the attach endpoints set
/// <c>ProfilePhotoUrl</c> straight through <see cref="AppDbContext"/>. That keeps the ownership rules of
/// "which photo belongs to which profile" in one place, without a second writer inside Jared's controllers.
/// </para>
/// <para>
/// Three deliberate decisions:
/// </para>
/// <list type="bullet">
/// <item>The type of an upload is decided by its magic bytes. The browser's <c>Content-Type</c> and the file name
/// are attacker-controlled and are ignored entirely.</item>
/// <item>Metadata is stripped before the bytes are stored (<see cref="ImageSanitizer"/>), so a photo published on
/// a profile can never carry the GPS coordinates of the phone that took it.</item>
/// <item><c>GET api/photos/{id}</c> is anonymous. A browser loading <c>&lt;img src&gt;</c> sends no bearer token,
/// and these are public profile photos by definition; ids are random GUIDs and the response is marked
/// <c>nosniff</c> with a day of public caching.</item>
/// </list>
/// </remarks>
[ApiController]
// Literal, not PhotoUrl.Prefix: an attribute argument has to be a constant. PhotosControllerTests pins the two
// together, so moving the prefix without moving this route fails the build in tests rather than in production.
[Route("api/photos")]
public class PhotosController(
    AppDbContext db,
    IPhotoStorage storage,
    IOptions<PhotoOptions> options) : ControllerBase
{
    /// <summary>The size limit, enforced on the declared length and again on what is actually read.</summary>
    public const int MaxBytes = 2 * 1024 * 1024;

    /// <summary>How many photos one account may have stored at a time.</summary>
    public const int MaxPhotosPerUser = 10;

    /// <summary>Slack over <see cref="MaxBytes"/> for the multipart envelope; the file itself is still checked.</summary>
    public const int RequestLimit = MaxBytes + 64 * 1024;

    /// <summary>
    /// <c>POST api/photos</c> — one <c>multipart/form-data</c> field, <c>file</c>. Answers <c>{ id, url }</c>.
    /// </summary>
    /// <remarks>
    /// 400 for an empty, oversized or unparseable file, 415 for a type that is not JPEG or PNG, 409 when the
    /// account already holds <see cref="MaxPhotosPerUser"/> photos, 401 for a signed-out caller, 429 when the
    /// upload budget is exhausted.
    /// </remarks>
    [HttpPost]
    [Authorize(Policy = Policies.AnyUser)]
    [EnableRateLimiting(RateLimitingExtensions.UploadPolicy)]
    [RequestSizeLimit(RequestLimit)]
    public async Task<ActionResult<PhotoResponse>> Upload([FromForm] IFormFile? file)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(Problem("Choose a photo to upload.", "The upload was empty."));
        }

        if (file.Length > MaxBytes)
        {
            return BadRequest(Problem("That photo is too large.", "Photos must be 2 MB or smaller."));
        }

        var raw = await ReadAsync(file, HttpContext.RequestAborted);

        if (raw.Length == 0)
        {
            return BadRequest(Problem("Choose a photo to upload.", "The upload was empty."));
        }

        // Checked again rather than trusting the declared length: it is a claim from the client, not a measurement.
        if (raw.Length > MaxBytes)
        {
            return BadRequest(Problem("That photo is too large.", "Photos must be 2 MB or smaller."));
        }

        var format = ImageFormats.Detect(raw);

        if (format == ImageFormat.WebP)
        {
            return StatusCode(
                StatusCodes.Status415UnsupportedMediaType,
                Problem("WebP is not accepted.", "Upload a JPEG or a PNG. WebP's metadata cannot be removed reliably here."));
        }

        if (ImageFormats.ContentType(format) is not { } contentType)
        {
            return StatusCode(
                StatusCodes.Status415UnsupportedMediaType,
                Problem("That file is not a JPEG or a PNG.", "Photos must be a JPEG or a PNG image."));
        }

        var sanitized = ImageSanitizer.Strip(raw, format);

        if (sanitized is null)
        {
            return BadRequest(Problem(
                "That image could not be read.",
                "The file is damaged or is not the image type it claims to be."));
        }

        var userId = User.GetUserId();

        if (await storage.CountForUserAsync(userId, HttpContext.RequestAborted) >= MaxPhotosPerUser)
        {
            return Conflict(Problem(
                "You have too many photos stored.",
                $"Each account may store up to {MaxPhotosPerUser} photos. Remove one before uploading another."));
        }

        var stored = await storage.SaveAsync(contentType, sanitized, userId, HttpContext.RequestAborted);

        return CreatedAtAction(nameof(Get), new { id = stored.Id }, new PhotoResponse
        {
            Id = stored.Id,
            Url = PhotoUrl.Build(Request, options.Value, stored.Id)
        });
    }

    /// <summary><c>GET api/photos/{id}</c> — the bytes, for anybody. Anonymous by design; see the class remarks.</summary>
    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    public async Task<IActionResult> Get(Guid id)
    {
        var photo = await storage.GetAsync(id, HttpContext.RequestAborted);

        if (photo is null)
        {
            return NotFound();
        }

        // A photo row is immutable once written — a replacement is a new row with a new id — so the id and the
        // length identify this content for good and a strong ETag can never describe different bytes.
        var etag = $"\"{photo.Id:N}-{photo.Data.LongLength}\"";

        Response.Headers.ETag = etag;
        Response.Headers.CacheControl = "public, max-age=86400";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        // SecurityHeaders defaults the API to same-site, which blocks <img src> on Render because
        // doggodex-web.onrender.com and doggodex-api.onrender.com are cross-site under the onrender.com PSL.
        Response.Headers["Cross-Origin-Resource-Policy"] = "cross-origin";

        if (Matches(Request.Headers.IfNoneMatch.ToString(), etag))
        {
            return StatusCode(StatusCodes.Status304NotModified);
        }

        return File(photo.Data, photo.ContentType);
    }

    // --- ATTACH ----------------------------------------------------------------------------------------------
    //
    // The three profiles keep their photo in ProfilePhotoUrl, which Jared's controllers also write. These
    // endpoints are the only path that stores one of *our* URLs, and each is guarded by the role and by
    // ownership: an Owner may decorate their own profile and their own dogs, a business only its own page, and
    // nobody may attach a photo another account uploaded.

    /// <summary><c>PUT api/photos/attach/owner</c> — the signed-in Owner's own profile.</summary>
    [HttpPut("attach/owner")]
    [Authorize(Policy = Policies.OwnerOnly)]
    public async Task<IActionResult> AttachToOwner(AttachPhotoRequest request)
    {
        var owner = await db.Owners.FirstOrDefaultAsync(
            candidate => candidate.UserId == User.GetUserId(), HttpContext.RequestAborted);

        if (owner is null)
        {
            return NotFound(Problem("You do not have an owner profile yet.", "Create your profile, then add a photo."));
        }

        return await AttachAsync(request.PhotoId, owner.ProfilePhotoUrl, url => owner.ProfilePhotoUrl = url);
    }

    /// <summary><c>PUT api/photos/attach/dog/{dogId}</c> — only that dog's owner.</summary>
    [HttpPut("attach/dog/{dogId:guid}")]
    [Authorize(Policy = Policies.OwnerOnly)]
    public async Task<IActionResult> AttachToDog(Guid dogId, AttachPhotoRequest request)
    {
        var owner = await db.Owners.AsNoTracking().FirstOrDefaultAsync(
            candidate => candidate.UserId == User.GetUserId(), HttpContext.RequestAborted);

        if (owner is null)
        {
            return NotFound(Problem("You do not have an owner profile yet.", "Create your profile, then add dogs."));
        }

        var dog = await db.Dogs.FirstOrDefaultAsync(candidate => candidate.Id == dogId, HttpContext.RequestAborted);

        // Someone else's dog is a 403, not a 404: the caller is told they may not do this rather than being
        // told the dog exists. Either way nothing about the dog is returned.
        if (dog is null || dog.OwnerId != owner.Id)
        {
            return Forbid();
        }

        return await AttachAsync(request.PhotoId, dog.ProfilePhotoUrl, url => dog.ProfilePhotoUrl = url);
    }

    /// <summary><c>PUT api/photos/attach/establishment</c> — the signed-in business's own page.</summary>
    [HttpPut("attach/establishment")]
    [Authorize(Policy = Policies.BusinessOnly)]
    public async Task<IActionResult> AttachToEstablishment(AttachPhotoRequest request)
    {
        var establishment = await db.Establishments.FirstOrDefaultAsync(
            candidate => candidate.UserId == User.GetUserId(), HttpContext.RequestAborted);

        if (establishment is null)
        {
            return NotFound(Problem("You have not published your business yet.", "Create the page, then add a photo."));
        }

        return await AttachAsync(
            request.PhotoId,
            establishment.ProfilePhotoUrl,
            url => establishment.ProfilePhotoUrl = url);
    }

    /// <summary><c>DELETE api/photos/attach/owner</c> — removes the photo from the signed-in Owner's profile.</summary>
    [HttpDelete("attach/owner")]
    [Authorize(Policy = Policies.OwnerOnly)]
    public async Task<IActionResult> RemoveFromOwner()
    {
        var owner = await db.Owners.FirstOrDefaultAsync(
            candidate => candidate.UserId == User.GetUserId(), HttpContext.RequestAborted);

        if (owner is null)
        {
            return NotFound(Problem("You do not have an owner profile yet.", "There is no photo to remove."));
        }

        return await ClearAsync(owner.ProfilePhotoUrl, () => owner.ProfilePhotoUrl = null);
    }

    /// <summary><c>DELETE api/photos/attach/dog/{dogId}</c> — only that dog's owner.</summary>
    [HttpDelete("attach/dog/{dogId:guid}")]
    [Authorize(Policy = Policies.OwnerOnly)]
    public async Task<IActionResult> RemoveFromDog(Guid dogId)
    {
        var owner = await db.Owners.AsNoTracking().FirstOrDefaultAsync(
            candidate => candidate.UserId == User.GetUserId(), HttpContext.RequestAborted);

        if (owner is null)
        {
            return NotFound(Problem("You do not have an owner profile yet.", "There is no photo to remove."));
        }

        var dog = await db.Dogs.FirstOrDefaultAsync(candidate => candidate.Id == dogId, HttpContext.RequestAborted);

        if (dog is null || dog.OwnerId != owner.Id)
        {
            return Forbid();
        }

        return await ClearAsync(dog.ProfilePhotoUrl, () => dog.ProfilePhotoUrl = null);
    }

    /// <summary><c>DELETE api/photos/attach/establishment</c> — removes the photo from the business page.</summary>
    [HttpDelete("attach/establishment")]
    [Authorize(Policy = Policies.BusinessOnly)]
    public async Task<IActionResult> RemoveFromEstablishment()
    {
        var establishment = await db.Establishments.FirstOrDefaultAsync(
            candidate => candidate.UserId == User.GetUserId(), HttpContext.RequestAborted);

        if (establishment is null)
        {
            return NotFound(Problem("You have not published your business yet.", "There is no photo to remove."));
        }

        return await ClearAsync(establishment.ProfilePhotoUrl, () => establishment.ProfilePhotoUrl = null);
    }

    /// <summary>
    /// Attaches <paramref name="photoId"/> and stores its absolute URL through <paramref name="assign"/>,
    /// deleting the photo it replaces — but only if that one was stored here.
    /// </summary>
    private async Task<IActionResult> AttachAsync(Guid photoId, string? previousUrl, Action<string> assign)
    {
        if (photoId == Guid.Empty)
        {
            return BadRequest(Problem("Choose a photo.", "No photo was named."));
        }

        var photo = await storage.GetAsync(photoId, HttpContext.RequestAborted);

        if (photo is null)
        {
            return NotFound(Problem("That photo no longer exists.", "Upload it again."));
        }

        // Someone else's upload is never attachable, whatever profile is being decorated: the photo belongs to
        // the account that stored it, and a GUID is not a permission.
        if (photo.UploadedByUserId != User.GetUserId())
        {
            return Forbid();
        }

        assign(PhotoUrl.Build(Request, options.Value, photo.Id));

        // Replacing a photo deletes the old bytes instead of leaving them unreachable: the per-account budget is
        // meant for photos that exist. A URL that is not ours (an older profile with an external link) is left
        // alone — it is not ours to delete.
        if (previousUrl is not null
            && PhotoUrl.TryGetId(previousUrl, out var replaced)
            && replaced != photo.Id)
        {
            await storage.DeleteAsync(replaced, HttpContext.RequestAborted);
        }

        // Saves the assignment above (the delete may already have saved both).
        await db.SaveChangesAsync(HttpContext.RequestAborted);

        return NoContent();
    }

    /// <summary>Clears the stored URL through <paramref name="clear"/> and deletes the photo it pointed at, if ours.</summary>
    private async Task<IActionResult> ClearAsync(string? currentUrl, Action clear)
    {
        clear();

        if (currentUrl is not null && PhotoUrl.TryGetId(currentUrl, out var stored))
        {
            await storage.DeleteAsync(stored, HttpContext.RequestAborted);
        }

        await db.SaveChangesAsync(HttpContext.RequestAborted);

        return NoContent();
    }

    private static ProblemDetails Problem(string title, string detail) => new() { Title = title, Detail = detail };

    /// <summary>
    /// Reads the file, stopping as soon as it is longer than <see cref="MaxBytes"/> so an oversized upload cannot
    /// be used to fill memory; the caller turns the oversized result into a 400.
    /// </summary>
    private static async Task<byte[]> ReadAsync(IFormFile file, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[80 * 1024];

        await using var stream = file.OpenReadStream();

        while (buffer.Length <= MaxBytes)
        {
            var read = await stream.ReadAsync(chunk, cancellationToken);

            if (read == 0)
            {
                break;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    /// <summary>
    /// Whether an <c>If-None-Match</c> header names <paramref name="etag"/>. Compared by hand because the only
    /// thing needed is an exact match — weak or strong — against the one tag this response can carry.
    /// </summary>
    private static bool Matches(string? ifNoneMatch, string etag)
    {
        if (string.IsNullOrWhiteSpace(ifNoneMatch))
        {
            return false;
        }

        if (ifNoneMatch.Trim() == "*")
        {
            return true;
        }

        foreach (var candidate in ifNoneMatch.Split(','))
        {
            var tag = candidate.Trim();

            if (tag.StartsWith("W/", StringComparison.OrdinalIgnoreCase))
            {
                tag = tag[2..];
            }

            if (string.Equals(tag, etag, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
