using System.ComponentModel.DataAnnotations;
using DoggoDex.Shared.Common;
using DoggoDex.Shared.Models;
using DoggoDex.Shared.Reviews;

namespace DoggoDex.Web.Api;

/// <summary>
/// In-memory <see cref="IReviewApi"/> that behaves like the merged review endpoint: rows are keyed by owner or
/// dog id, approved reviews are public — plus your own pending ones, never hidden — newest first, and a
/// second review for the same target is rejected as a duplicate. A new review is stored as
/// <see cref="ModerationStatus.Approved"/>, which is what <c>ReviewsController.Create</c> does, so the mock
/// does not pretend to have a moderation queue the API does not have.
/// </summary>
public sealed class MockReviewApi : IReviewApi
{
    /// <summary>Same defaults as the real client, so both paginate identically.</summary>
    public const int DefaultPageSize = HttpReviewApi.DefaultPageSize;

    public const int MaxPageSize = HttpReviewApi.MaxPageSize;

    private readonly List<ReviewResponse> reviews;
    private readonly MockCurrentUser user;
    private readonly Lock gate = new();

    public MockReviewApi()
        : this(MockReviewData.Reviews, MockCurrentUser.Instance)
    {
    }

    /// <param name="reviews">Seed rows. Copied, so posting never mutates the shared seed.</param>
    /// <param name="user">Stands in for the signed-in user and supplies the reviewer identity.</param>
    public MockReviewApi(IReadOnlyList<ReviewResponse> reviews, MockCurrentUser user)
    {
        this.reviews = [.. reviews];
        this.user = user;
    }

    public bool CanSubmitReviews => true;

    public Guid? CurrentUserId => user.Id;

    public Task<PagedResult<ReviewResponse>> ListAsync(
        ReviewTarget target,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize <= 0 ? DefaultPageSize : pageSize, 1, MaxPageSize);

        lock (gate)
        {
            var visible = Visible(target);

            return Task.FromResult(new PagedResult<ReviewResponse>
            {
                Items = visible.Skip((page - 1) * pageSize).Take(pageSize).ToList(),
                Page = page,
                PageSize = pageSize,
                TotalCount = visible.Count
            });
        }
    }

    public Task<IReadOnlyList<ReviewResponse>> ListAllAsync(
        ReviewTarget target,
        CancellationToken cancellationToken = default)
    {
        lock (gate)
        {
            IReadOnlyList<ReviewResponse> visible = Visible(target);

            return Task.FromResult(visible);
        }
    }

    public Task<CreateReviewOutcome> CreateAsync(
        ReviewTarget target,
        CreateReviewRequest request,
        CancellationToken cancellationToken = default)
    {
        var profile = MockProfileData.Profiles.FirstOrDefault(candidate =>
            candidate.Id == target.Id && IsDogProfile(candidate) == target.IsDog);

        if (profile is null)
        {
            return Task.FromResult(new CreateReviewOutcome(
                CreateReviewStatus.NotFound,
                Message: "That profile no longer exists."));
        }

        var errors = Validate(request);

        if (errors.Count > 0)
        {
            return Task.FromResult(new CreateReviewOutcome(
                CreateReviewStatus.Invalid,
                Message: "Some of the scores need attention.",
                Errors: errors));
        }

        lock (gate)
        {
            // One review per reviewer per target, whatever its moderation state — the API's 409.
            if (reviews.Any(review => review.ReviewerId == user.Id && BelongsTo(review, target)))
            {
                return Task.FromResult(new CreateReviewOutcome(
                    CreateReviewStatus.Duplicate,
                    Message: "You have already reviewed this profile."));
            }

            var review = new ReviewResponse
            {
                Id = Guid.NewGuid(),
                ReviewerId = user.Id,
                ReviewerType = user.ReviewerType,
                OwnerId = target.IsDog ? null : target.Id,
                DogId = target.IsDog ? target.Id : null,
                LeashManners = request.LeashManners,
                NoiseControl = request.NoiseControl,
                SocialReactivity = request.SocialReactivity,
                OwnerAttentiveness = request.OwnerAttentiveness,
                Cleanliness = request.Cleanliness,
                OverallRating = Math.Round(
                    (request.LeashManners + request.NoiseControl + request.SocialReactivity
                        + request.OwnerAttentiveness + request.Cleanliness) / 5.0m,
                    2,
                    MidpointRounding.AwayFromZero),
                WrittenFeedback = string.IsNullOrWhiteSpace(request.WrittenFeedback)
                    ? null
                    : request.WrittenFeedback.Trim(),
                CreatedAt = DateTime.UtcNow,
                ModerationStatus = ModerationStatus.Approved
            };

            reviews.Add(review);

            return Task.FromResult(new CreateReviewOutcome(CreateReviewStatus.Created, review));
        }
    }

    private static bool IsDogProfile(MockProfile profile) => profile.Type == MockProfileData.DogType;

    /// <summary>
    /// The rows this mock lists for <paramref name="target"/>, newest first. Both listing methods go through
    /// here, so "what is visible" (approved, plus your own pending, never hidden) is answered once.
    /// Callers hold <see cref="gate"/>.
    /// </summary>
    private IReadOnlyList<ReviewResponse> Visible(ReviewTarget target) =>
        reviews
            .Where(review => BelongsTo(review, target) && IsVisible(review))
            .OrderByDescending(review => review.CreatedAt)
            .ThenBy(review => review.Id)
            .ToList();

    /// <summary>Approved is public; pending is visible to its author; hidden is never visible.</summary>
    private bool IsVisible(ReviewResponse review) => review.ModerationStatus switch
    {
        ModerationStatus.Approved => true,
        ModerationStatus.Pending => review.ReviewerId == user.Id,
        _ => false
    };

    private static bool BelongsTo(ReviewResponse review, ReviewTarget target) =>
        target.IsDog ? review.DogId == target.Id : review.OwnerId == target.Id;

    /// <summary>
    /// Runs the annotations on <see cref="CreateReviewRequest"/>, so the rules live in one place and the mock
    /// rejects exactly what the API's model binding would.
    /// </summary>
    private static Dictionary<string, string[]> Validate(CreateReviewRequest request)
    {
        var results = new List<ValidationResult>();

        if (Validator.TryValidateObject(request, new ValidationContext(request), results, validateAllProperties: true))
        {
            return [];
        }

        return results
            .SelectMany(result => (result.MemberNames.Any() ? result.MemberNames : ["request"])
                .Select(member => (Member: member, Message: result.ErrorMessage ?? "Invalid value.")))
            .GroupBy(entry => entry.Member)
            .ToDictionary(group => group.Key, group => group.Select(entry => entry.Message).ToArray());
    }
}
