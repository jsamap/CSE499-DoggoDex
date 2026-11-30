using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DoggoDex.Shared.Common;
using DoggoDex.Shared.Reviews;
using Microsoft.AspNetCore.Mvc;

namespace DoggoDex.Web.Api;

/// <summary>
/// Client for the review endpoints, typed against the shared DTOs and tolerant about how the API
/// serializes its enums (see <see cref="ReviewJson"/>).
/// </summary>
public sealed class HttpReviewApi(HttpClient http) : IReviewApi
{
    /// <summary>
    /// TODO(auth): always false for now. Writing a review needs <c>Authorization: Bearer</c> and this
    /// project has no sign-in flow yet (DOG-11 is Emeribe's), so the form tells the user sign-in is
    /// required instead of posting a request that cannot succeed. Flip this to true in the same change
    /// that adds the token — <see cref="CreateAsync"/> is already wired for it.
    /// </summary>
    public bool CanSubmitReviews => false;

    /// <summary>TODO(auth): null until the token's claims are available in the web app.</summary>
    public Guid? CurrentUserId => null;

    public async Task<PagedResult<ReviewResponse>> ListAsync(
        string slug,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var url = $"api/profiles/{Uri.EscapeDataString(slug)}/reviews?page={page}&pageSize={pageSize}";

        using var response = await http.GetAsync(url, cancellationToken).ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            // The page owning the slug has already decided it exists; an empty page is the least
            // surprising answer and keeps the section rendering instead of throwing.
            return new PagedResult<ReviewResponse> { Page = page, PageSize = pageSize };
        }

        response.EnsureSuccessStatusCode();

        var result = await response.Content
            .ReadFromJsonAsync<PagedResult<ReviewResponse>>(ReviewJson.Options, cancellationToken)
            .ConfigureAwait(false);

        return result ?? throw new InvalidOperationException($"GET {url} returned an empty body.");
    }

    public async Task<CreateReviewOutcome> CreateAsync(
        string slug,
        CreateReviewRequest request,
        CancellationToken cancellationToken = default)
    {
        // TODO(auth): add the bearer token here (DelegatingHandler or HttpRequestMessage) once sign-in
        // exists; until then this call is reachable only from code, never from the UI.
        var url = $"api/profiles/{Uri.EscapeDataString(slug)}/reviews";

        using var response = await http
            .PostAsJsonAsync(url, request, ReviewJson.Options, cancellationToken)
            .ConfigureAwait(false);

        return response.StatusCode switch
        {
            HttpStatusCode.Created or HttpStatusCode.OK => new CreateReviewOutcome(
                CreateReviewStatus.Created,
                await ReadReviewAsync(response, cancellationToken).ConfigureAwait(false)),

            HttpStatusCode.BadRequest => new CreateReviewOutcome(
                CreateReviewStatus.Invalid,
                Message: "Some of the scores need attention.",
                Errors: await ReadValidationErrorsAsync(response, cancellationToken).ConfigureAwait(false)),

            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => new CreateReviewOutcome(
                CreateReviewStatus.Unauthenticated,
                Message: "Sign in to write a review."),

            HttpStatusCode.Conflict => new CreateReviewOutcome(
                CreateReviewStatus.Duplicate,
                Message: "You have already reviewed this profile."),

            HttpStatusCode.NotFound => new CreateReviewOutcome(
                CreateReviewStatus.NotFound,
                Message: $"No profile matches '{slug}'."),

            _ => new CreateReviewOutcome(
                CreateReviewStatus.Unavailable,
                Message: $"The review service answered {(int)response.StatusCode}.")
        };
    }

    private static async Task<ReviewResponse?> ReadReviewAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        try
        {
            return await response.Content
                .ReadFromJsonAsync<ReviewResponse>(ReviewJson.Options, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (JsonException)
        {
            // 201 with an empty body is legal; the caller only needs the status.
            return null;
        }
    }

    private static async Task<IReadOnlyDictionary<string, string[]>?> ReadValidationErrorsAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        try
        {
            var problem = await response.Content
                .ReadFromJsonAsync<ValidationProblemDetails>(ReviewJson.Options, cancellationToken)
                .ConfigureAwait(false);

            return problem?.Errors?.ToDictionary(entry => entry.Key, entry => entry.Value);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
