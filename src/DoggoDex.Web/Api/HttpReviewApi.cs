using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DoggoDex.Shared.Common;
using DoggoDex.Shared.Reviews;
using Microsoft.AspNetCore.Mvc;

namespace DoggoDex.Web.Api;

/// <summary>
/// Client for main's review endpoints, typed against the shared DTOs and tolerant about how the API
/// serializes its enums (see <see cref="ReviewJson"/>).
/// </summary>
public sealed class HttpReviewApi(HttpClient http, IApiTokenStore tokens) : IReviewApi
{
    /// <summary>Page size used when the caller asks for 0 or less.</summary>
    public const int DefaultPageSize = 20;

    /// <summary>Largest page the UI will ask for; the API has no paging of its own to clamp against.</summary>
    public const int MaxPageSize = 50;

    /// <summary>Posting needs a bearer token; without one the form says so instead of posting a 401.</summary>
    public bool CanSubmitReviews => tokens.Token is not null;

    public Guid? CurrentUserId => ApiToken.Subject(tokens.Token);

    public async Task<PagedResult<ReviewResponse>> ListAsync(
        ReviewTarget target,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize <= 0 ? DefaultPageSize : pageSize, 1, MaxPageSize);

        var all = await ListAllAsync(target, cancellationToken).ConfigureAwait(false);

        // GET api/reviews answers every approved review for the target as a bare array, so the page is cut
        // here. When the API grows page/pageSize this becomes a pass-through and nothing else changes.
        return new PagedResult<ReviewResponse>
        {
            Items = all.Skip((page - 1) * pageSize).Take(pageSize).ToList(),
            Page = page,
            PageSize = pageSize,
            TotalCount = all.Count
        };
    }

    public async Task<IReadOnlyList<ReviewResponse>> ListAllAsync(
        ReviewTarget target,
        CancellationToken cancellationToken = default)
    {
        var url = target.IsDog
            ? $"api/reviews?dogId={target.Id}"
            : $"api/reviews?ownerId={target.Id}";

        using var response = await http.GetAsync(url, cancellationToken).ConfigureAwait(false);

        response.EnsureSuccessStatusCode();

        return await response.Content
            .ReadFromJsonAsync<List<ReviewResponse>>(ReviewJson.Options, cancellationToken)
            .ConfigureAwait(false) ?? throw new InvalidOperationException($"GET {url} returned an empty body.");
    }

    public async Task<CreateReviewOutcome> CreateAsync(
        ReviewTarget target,
        CreateReviewRequest request,
        CancellationToken cancellationToken = default)
    {
        // The target lives in the body (OwnerId or DogId, never both) because that is main's contract; the
        // caller's request is copied rather than mutated so a retry from the form posts the same thing twice.
        var body = new CreateReviewRequest
        {
            OwnerId = target.IsDog ? null : target.Id,
            DogId = target.IsDog ? target.Id : null,
            LeashManners = request.LeashManners,
            NoiseControl = request.NoiseControl,
            SocialReactivity = request.SocialReactivity,
            OwnerAttentiveness = request.OwnerAttentiveness,
            Cleanliness = request.Cleanliness,
            WrittenFeedback = request.WrittenFeedback
        };

        using var response = await http
            .PostAsJsonAsync("api/reviews", body, ReviewJson.Options, cancellationToken)
            .ConfigureAwait(false);

        return response.StatusCode switch
        {
            HttpStatusCode.Created or HttpStatusCode.OK => new CreateReviewOutcome(
                CreateReviewStatus.Created,
                await ReadReviewAsync(response, cancellationToken).ConfigureAwait(false)),

            HttpStatusCode.BadRequest => await ReadBadRequestAsync(response, cancellationToken).ConfigureAwait(false),

            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => new CreateReviewOutcome(
                CreateReviewStatus.Unauthenticated,
                Message: "Sign in to write a review."),

            HttpStatusCode.Conflict => new CreateReviewOutcome(
                CreateReviewStatus.Duplicate,
                Message: await ReadProblemTitleAsync(response, cancellationToken).ConfigureAwait(false)
                    ?? "You have already reviewed this profile."),

            HttpStatusCode.NotFound => new CreateReviewOutcome(
                CreateReviewStatus.NotFound,
                Message: "That profile no longer exists."),

            _ => new CreateReviewOutcome(
                CreateReviewStatus.Unavailable,
                Message: $"The review service answered {(int)response.StatusCode}.")
        };
    }

    /// <summary>
    /// 400 covers two very different answers: per-field validation from the model binder, and the API's own
    /// rule violations (reviewing yourself, no target). Render whichever arrived instead of assuming scores.
    /// </summary>
    private static async Task<CreateReviewOutcome> ReadBadRequestAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        try
        {
            var problem = await response.Content
                .ReadFromJsonAsync<ValidationProblemDetails>(ReviewJson.Options, cancellationToken)
                .ConfigureAwait(false);

            if (problem?.Errors is { Count: > 0 } errors)
            {
                return new CreateReviewOutcome(
                    CreateReviewStatus.Invalid,
                    Message: "Some of the scores need attention.",
                    Errors: errors.ToDictionary(entry => entry.Key, entry => entry.Value));
            }

            return new CreateReviewOutcome(
                CreateReviewStatus.Invalid,
                Message: problem?.Detail ?? problem?.Title ?? "The review was rejected.");
        }
        catch (JsonException)
        {
            return new CreateReviewOutcome(CreateReviewStatus.Invalid, Message: "The review was rejected.");
        }
    }

    private static async Task<string?> ReadProblemTitleAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        try
        {
            var problem = await response.Content
                .ReadFromJsonAsync<ProblemDetails>(ReviewJson.Options, cancellationToken)
                .ConfigureAwait(false);

            return problem?.Title ?? problem?.Detail;
        }
        catch (JsonException)
        {
            return null;
        }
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
}
