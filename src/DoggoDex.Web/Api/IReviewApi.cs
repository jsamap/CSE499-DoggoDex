using DoggoDex.Shared.Common;
using DoggoDex.Shared.Reviews;

namespace DoggoDex.Web.Api;

/// <summary>
/// Review endpoints, expressed with the shared DTOs so the mock and the real client stay
/// interchangeable.
/// </summary>
/// <remarks>
/// ASSUMED CONTRACT, PENDING JARED (DOG-18..20), agreed for the mock layer only:
/// <list type="bullet">
/// <item><c>GET api/profiles/{slug}/reviews?page=&amp;pageSize=</c> — approved reviews, newest first,
/// page size clamped exactly like search (20 default, 50 max) with the clamped value echoed back.
/// An author also sees their own pending review; hidden reviews never come back.</item>
/// <item><c>POST api/profiles/{slug}/reviews</c> — body is <see cref="CreateReviewRequest"/>;
/// 401 for anonymous callers, 409 for a duplicate, 400 with ProblemDetails for validation.</item>
/// <item>The server decides the reviewer and its type from the token: an <c>Establishment</c> reviewer
/// becomes <c>Business</c>, every other role <c>Community</c>.</item>
/// <item>Edit and delete are out of scope this sprint.</item>
/// </list>
/// </remarks>
public interface IReviewApi
{
    /// <param name="slug">Owner or dog profile slug, case-insensitive.</param>
    /// <param name="page">1-based; values below 1 are treated as 1.</param>
    /// <param name="pageSize">
    /// 1-50; 0 or negative means 20. Read <see cref="PagedResult{T}.PageSize"/> back from the response
    /// instead of echoing the request — the server clamps silently.
    /// </param>
    Task<PagedResult<ReviewResponse>> ListAsync(
        string slug,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default);

    /// <summary>Posts a review for the signed-in user and returns what the UI should say about it.</summary>
    Task<CreateReviewOutcome> CreateAsync(
        string slug,
        CreateReviewRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// False until the web app can authenticate: posting needs a bearer token and this project has no
    /// sign-in flow yet, so the real client is flagged as unusable for submission and the form says so
    /// instead of failing silently. TODO(auth): flip this in <see cref="HttpReviewApi"/> when sign-in
    /// lands. The mock reports true so the form is developable.
    /// </summary>
    bool CanSubmitReviews { get; }

    /// <summary>
    /// The signed-in user's id, or null while there is no sign-in. Used to badge "awaiting moderation"
    /// on your own pending review.
    /// </summary>
    Guid? CurrentUserId { get; }
}

/// <summary>How a review submission ended, in terms the UI can render.</summary>
public enum CreateReviewStatus
{
    /// <summary>201 — stored, awaiting moderation.</summary>
    Created,

    /// <summary>401/403 — no usable token.</summary>
    Unauthenticated,

    /// <summary>409 — this reviewer already reviewed this profile.</summary>
    Duplicate,

    /// <summary>400 — one or more scores or the feedback failed validation.</summary>
    Invalid,

    /// <summary>404 — no such profile.</summary>
    NotFound,

    /// <summary>Anything else (5xx, network), or submission blocked locally.</summary>
    Unavailable
}

/// <summary>Result of <see cref="IReviewApi.CreateAsync"/>.</summary>
public sealed record CreateReviewOutcome(
    CreateReviewStatus Status,
    ReviewResponse? Review = null,
    string? Message = null,
    IReadOnlyDictionary<string, string[]>? Errors = null)
{
    public bool IsSuccess => Status == CreateReviewStatus.Created;

    /// <summary>First validation message for <paramref name="field"/>, or an empty string.</summary>
    public string ErrorFor(string field) =>
        Errors?.FirstOrDefault(entry => string.Equals(entry.Key, field, StringComparison.OrdinalIgnoreCase))
            .Value is { Length: > 0 } messages
            ? messages[0]
            : "";
}
