using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DoggoDex.Shared.Photos;

namespace DoggoDex.Web.Api;

/// <summary>
/// Real client for <c>PhotosController</c>: the upload, the three attach calls and the three removals.
/// </summary>
/// <remarks>
/// A 401 becomes <see cref="SignInRequiredException"/>, exactly like <see cref="HttpOwnerApi"/> and
/// <see cref="HttpDogApi"/> — a signed-out visitor is sent to /login rather than shown a photo error. Everything
/// else keeps its meaning: 415 stays "not a JPEG or PNG", 409 "ten photos already", 413 "too big", 429 "wait a
/// minute", 403 "not yours", 404 "no profile / no photo", 5xx "try again".
/// </remarks>
public sealed class HttpPhotoApi(HttpClient http) : IPhotoApi
{
    /// <summary>The form field the API reads (<c>[FromForm] IFormFile? file</c>).</summary>
    public const string FieldName = "file";

    public async Task<PhotoOutcome> UploadAsync(IFormFile file, CancellationToken cancellationToken = default)
    {
        using var content = new MultipartFormDataContent();
        using var part = new StreamContent(file.OpenReadStream());

        // Sent as a claim, never trusted by the API — it decides the type from the bytes. Still worth setting:
        // an intermediary that logs the part should log the truth.
        part.Headers.ContentType = new MediaTypeHeaderValue(
            string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType);

        content.Add(part, FieldName, file.FileName);

        using var response = await http
            .PostAsync("api/photos", content, cancellationToken)
            .ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new SignInRequiredException("POST api/photos needs a signed-in user.");
        }

        if (!response.IsSuccessStatusCode)
        {
            return await FailureAsync(response, cancellationToken).ConfigureAwait(false);
        }

        var photo = await ReadPhotoAsync(response, cancellationToken).ConfigureAwait(false);

        return photo is null
            ? new PhotoOutcome(PhotoOutcomeStatus.Unavailable, Message: "The photo service returned an empty body.")
            : new PhotoOutcome(PhotoOutcomeStatus.Uploaded, photo);
    }

    /// <summary>
    /// The <c>201</c>'s body, or <c>null</c> when it is missing or unreadable. An upload that answers with nothing
    /// usable is not a photo: an attach needs the id, and without one there is nothing to attach. The page says so
    /// rather than the request throwing a JSON error a visitor cannot act on.
    /// </summary>
    private static async Task<PhotoResponse?> ReadPhotoAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        try
        {
            return await response.Content
                .ReadFromJsonAsync<PhotoResponse>(cancellationToken)
                .ConfigureAwait(false);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    public Task<PhotoOutcome> AttachToOwnerAsync(Guid photoId, CancellationToken cancellationToken = default) =>
        AttachAsync("api/photos/attach/owner", photoId, cancellationToken);

    public Task<PhotoOutcome> AttachToDogAsync(
        Guid dogId,
        Guid photoId,
        CancellationToken cancellationToken = default) =>
        AttachAsync($"api/photos/attach/dog/{dogId}", photoId, cancellationToken);

    public Task<PhotoOutcome> AttachToEstablishmentAsync(
        Guid photoId,
        CancellationToken cancellationToken = default) =>
        AttachAsync("api/photos/attach/establishment", photoId, cancellationToken);

    public Task<PhotoOutcome> RemoveFromOwnerAsync(CancellationToken cancellationToken = default) =>
        RemoveAsync("api/photos/attach/owner", cancellationToken);

    public Task<PhotoOutcome> RemoveFromDogAsync(Guid dogId, CancellationToken cancellationToken = default) =>
        RemoveAsync($"api/photos/attach/dog/{dogId}", cancellationToken);

    public Task<PhotoOutcome> RemoveFromEstablishmentAsync(CancellationToken cancellationToken = default) =>
        RemoveAsync("api/photos/attach/establishment", cancellationToken);

    private async Task<PhotoOutcome> AttachAsync(string path, Guid photoId, CancellationToken cancellationToken)
    {
        using var response = await http
            .PutAsJsonAsync(path, new AttachPhotoRequest { PhotoId = photoId }, cancellationToken)
            .ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new SignInRequiredException($"PUT {path} needs a signed-in user.");
        }

        // 204 on success: there is no body to read, which is why this does not go through the JSON path.
        return response.IsSuccessStatusCode
            ? new PhotoOutcome(PhotoOutcomeStatus.Attached)
            : await FailureAsync(response, cancellationToken).ConfigureAwait(false);
    }

    private async Task<PhotoOutcome> RemoveAsync(string path, CancellationToken cancellationToken)
    {
        using var response = await http.DeleteAsync(path, cancellationToken).ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new SignInRequiredException($"DELETE {path} needs a signed-in user.");
        }

        return response.IsSuccessStatusCode
            ? new PhotoOutcome(PhotoOutcomeStatus.Removed)
            : await FailureAsync(response, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Turns a refusal into the outcome the page renders, keeping the API's own explanation where it gave one. The
    /// body is read the same way the account clients read it (<see cref="ApiProblem"/>), so a photo error and a
    /// profile error are worded consistently.
    /// </summary>
    private static async Task<PhotoOutcome> FailureAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var (message, _) = await ApiProblem.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return response.StatusCode switch
        {
            HttpStatusCode.BadRequest => new PhotoOutcome(
                PhotoOutcomeStatus.Rejected,
                Message: message ?? "That file could not be read as an image."),

            HttpStatusCode.UnsupportedMediaType => new PhotoOutcome(
                PhotoOutcomeStatus.Unsupported,
                Message: message ?? "That file is not a JPEG or a PNG."),

            // 413 is what Kestrel answers when the request is over the endpoint's own size limit, before the
            // action runs — a different status from the 400 an oversized *file* gets once it does.
            HttpStatusCode.RequestEntityTooLarge => new PhotoOutcome(
                PhotoOutcomeStatus.TooLarge,
                Message: message ?? "That photo is too large."),

            HttpStatusCode.Conflict => new PhotoOutcome(
                PhotoOutcomeStatus.TooMany,
                Message: message ?? "This account already stores as many photos as it may."),

            HttpStatusCode.Forbidden => new PhotoOutcome(
                PhotoOutcomeStatus.Forbidden,
                Message: message ?? "That photo belongs to another account."),

            HttpStatusCode.NotFound => new PhotoOutcome(
                PhotoOutcomeStatus.NotFound,
                Message: message ?? "That photo or profile no longer exists."),

            HttpStatusCode.TooManyRequests => new PhotoOutcome(
                PhotoOutcomeStatus.RateLimited,
                Message: message ?? "Too many uploads just now."),

            _ => new PhotoOutcome(
                PhotoOutcomeStatus.Unavailable,
                Message: message ?? $"The photo service answered {(int)response.StatusCode}.")
        };
    }
}
