using DoggoDex.Shared.Common;
using DoggoDex.Shared.Reviews;

namespace DoggoDex.Web.Api;

/// <summary>
/// One review target — exactly one of owner or dog, mirroring <c>CreateReviewRequest</c>. The profile page
/// already holds both halves (ProfileLookupResponse.Id and .Type), so neither this interface nor the
/// endpoints have to deal in slugs.
/// </summary>
public readonly record struct ReviewTarget(Guid Id, bool IsDog)
{
    public static ReviewTarget Owner(Guid ownerId) => new(ownerId, false);

    public static ReviewTarget Dog(Guid dogId) => new(dogId, true);
}

/// <summary>
/// The review endpoints the UI needs, expressed with the shared DTOs so the mock and the real client stay
/// interchangeable. The contract is the one merged on main (DOG-18..20, <c>ReviewsController</c>):
/// <list type="bullet">
/// <item><c>GET api/reviews?ownerId=</c> / <c>?dogId=</c> — approved reviews, newest first, and <b>not
/// paged</b>: the API answers a bare array. <see cref="ListAsync"/> therefore slices the requested page
/// locally and reports the true <see cref="PagedResult{T}.TotalCount"/>.</item>
/// <item><c>POST api/reviews</c> — 401 for anonymous callers, 400 for a self-review or an out-of-range
/// score, 409 for a duplicate. The body names <c>OwnerId</c> or <c>DogId</c>; the reviewer and the
/// reviewer type are derived from the bearer token.</item>
/// <item>The API stores a new review as <c>Approved</c> and its list only returns approved rows, so the
/// author-sees-own-pending rule cannot trigger today. Hidden rows are never returned.</item>
/// </list>
/// </summary>
public interface IReviewApi
{
    /// <param name="target">Whose profile the reviews belong to.</param>
    /// <param name="page">1-based; values below 1 are treated as 1.</param>
    /// <param name="pageSize">1-50; 0 or negative means 20.</param>
    Task<PagedResult<ReviewResponse>> ListAsync(
        ReviewTarget target,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Every approved review for <paramref name="target"/>, in the API's own newest-first order.
    /// </summary>
    /// <remarks>
    /// The endpoint is not paged — it answers one bare array — so this is the contract and <see cref="ListAsync"/>
    /// is the convenience that cuts a page out of it. Review sorting (DOG-22) has to see the whole list before it
    /// can order it; sorting only the five rows of the current page would put the lowest-rated review of page 1
    /// above the highest-rated review on page 2.
    /// </remarks>
    Task<IReadOnlyList<ReviewResponse>> ListAllAsync(
        ReviewTarget target,
        CancellationToken cancellationToken = default);

    /// <summary>Posts a review for the signed-in user and returns what the UI should say about it.</summary>
    Task<CreateReviewOutcome> CreateAsync(
        ReviewTarget target,
        CreateReviewRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// False until a bearer token is available: posting needs one, and without a sign-in flow the real
    /// client has nothing to send, so the form says so instead of failing with a 401. The mock reports true
    /// so the form is developable.
    /// </summary>
    bool CanSubmitReviews { get; }

    /// <summary>
    /// The signed-in user's id from the token's <c>sub</c> claim, or null while nobody is signed in. Used to
    /// badge "awaiting moderation" on your own pending review if the API ever returns one.
    /// </summary>
    Guid? CurrentUserId { get; }
}

/// <summary>How a review submission ended, in terms the UI can render.</summary>
public enum CreateReviewStatus
{
    /// <summary>201 — stored.</summary>
    Created,

    /// <summary>401/403 — no usable token.</summary>
    Unauthenticated,

    /// <summary>409 — this reviewer already reviewed this target.</summary>
    Duplicate,

    /// <summary>400 — a self-review, or one or more scores or the feedback failed validation.</summary>
    Invalid,

    /// <summary>404 — no such owner or dog.</summary>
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
