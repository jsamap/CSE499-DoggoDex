using DoggoDex.Shared.Common;
using DoggoDex.Shared.Reviews;
using DoggoDex.Web.Api;

namespace DoggoDex.Web.Tests.Components;

/// <summary>
/// An <see cref="IReviewApi"/> whose review list the test fills in, so <c>ReviewSection</c> can be rendered
/// for the "no reviews yet", "a page of reviews" and "the service is down" states.
/// </summary>
/// <remarks>
/// Listing slices locally, the way <see cref="HttpReviewApi"/> does for the API's unpaged array, so a paging
/// test exercises the same contract rather than a friendlier one.
/// </remarks>
internal sealed class FakeReviewApi : IReviewApi
{
    public List<ReviewResponse> Reviews { get; } = [];

    /// <summary>Thrown instead of answering, like the real client when the API is unreachable.</summary>
    public Exception? Failure { get; set; }

    public bool CanSubmitReviews { get; set; } = true;

    public Guid? CurrentUserId { get; set; }

    public List<CreateReviewRequest> Posts { get; } = [];

    public Task<PagedResult<ReviewResponse>> ListAsync(
        ReviewTarget target,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (Failure is not null)
        {
            return Task.FromException<PagedResult<ReviewResponse>>(Failure);
        }

        var effectivePage = Math.Max(1, page);
        var effectiveSize = pageSize <= 0 ? 20 : pageSize;
        var all = Sorted();

        return Task.FromResult(new PagedResult<ReviewResponse>
        {
            Items = all.Skip((effectivePage - 1) * effectiveSize).Take(effectiveSize).ToList(),
            Page = effectivePage,
            PageSize = effectiveSize,
            TotalCount = all.Count
        });
    }

    /// <summary>
    /// The whole list, newest first — the order <c>GET api/reviews</c> returns. Ordered rather than left in
    /// insertion order so a test can assert on what a visitor sees instead of on how it happened to be added.
    /// </summary>
    public Task<IReadOnlyList<ReviewResponse>> ListAllAsync(
        ReviewTarget target,
        CancellationToken cancellationToken = default)
    {
        if (Failure is not null)
        {
            return Task.FromException<IReadOnlyList<ReviewResponse>>(Failure);
        }

        return Task.FromResult<IReadOnlyList<ReviewResponse>>(Sorted());
    }

    private List<ReviewResponse> Sorted() => Reviews
        .OrderByDescending(review => review.CreatedAt)
        .ThenBy(review => review.Id)
        .ToList();

    public Task<CreateReviewOutcome> CreateAsync(
        ReviewTarget target,
        CreateReviewRequest request,
        CancellationToken cancellationToken = default)
    {
        Posts.Add(request);
        return Task.FromResult(new CreateReviewOutcome(CreateReviewStatus.Created));
    }
}
