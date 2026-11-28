using System.ComponentModel.DataAnnotations;
using DoggoDex.Shared.Common;
using DoggoDex.Shared.Models;
using DoggoDex.Shared.Reviews;

namespace DoggoDex.Web.Api;

/// <summary>
/// In-memory <see cref="IReviewApi"/> that behaves the way the assumed contract in
/// <see cref="IReviewApi"/> describes: approved reviews only — plus your own pending ones, never hidden
/// — newest first, paging clamped like search, the reviewer type decided from the fake user's role, and
/// a second review for the same profile rejected as a duplicate.
/// </summary>
public sealed class MockReviewApi : IReviewApi
{
    /// <summary>Same defaults as search, so the mock and the real API clamp identically.</summary>
    public const int DefaultPageSize = 20;

    public const int MaxPageSize = 50;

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
        string slug,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize <= 0 ? DefaultPageSize : pageSize, 1, MaxPageSize);

        lock (gate)
        {
            var visible = reviews
                .Where(review => BelongsTo(review, slug) && IsVisible(review))
                .OrderByDescending(review => review.CreatedAt)
                .ThenBy(review => review.Id)
                .ToList();

            return Task.FromResult(new PagedResult<ReviewResponse>
            {
                Items = visible.Skip((page - 1) * pageSize).Take(pageSize).ToList(),
                Page = page,
                PageSize = pageSize,
                TotalCount = visible.Count
            });
        }
    }

    public Task<CreateReviewOutcome> CreateAsync(
        string slug,
        CreateReviewRequest request,
        CancellationToken cancellationToken = default)
    {
        var profile = MockProfileData.Profiles.FirstOrDefault(candidate =>
            string.Equals(candidate.Slug, slug, StringComparison.OrdinalIgnoreCase));

        if (profile is null)
        {
            return Task.FromResult(new CreateReviewOutcome(
                CreateReviewStatus.NotFound,
                Message: $"No profile matches '{slug}'."));
        }

        var errors = Validate(request);

        if (errors.Count > 0)
        {
            return Task.FromResult(new CreateReviewOutcome(CreateReviewStatus.Invalid, Errors: errors));
        }

        lock (gate)
        {
            // One review per reviewer per profile, whatever its moderation state — matches the assumed 409.
            if (reviews.Any(review => review.ReviewerId == user.Id && BelongsTo(review, slug)))
            {
                return Task.FromResult(new CreateReviewOutcome(
                    CreateReviewStatus.Duplicate,
                    Message: "You have already reviewed this profile."));
            }

            var targetsDog = profile.Type == MockProfileData.DogType;

            var review = new ReviewResponse
            {
                Id = Guid.NewGuid(),
                ReviewerId = user.Id,
                ReviewerDisplayName = user.DisplayName,
                ReviewerType = user.ReviewerType,
                OwnerSlug = targetsDog ? null : slug,
                DogSlug = targetsDog ? slug : null,
                LeashManners = request.LeashManners,
                NoiseControl = request.NoiseControl,
                SocialReactivity = request.SocialReactivity,
                OwnerAttentiveness = request.OwnerAttentiveness,
                Cleanliness = request.Cleanliness,
                WrittenFeedback = string.IsNullOrWhiteSpace(request.WrittenFeedback)
                    ? null
                    : request.WrittenFeedback.Trim(),
                CreatedAt = DateTime.UtcNow,
                ModerationStatus = ModerationStatus.Pending
            };

            reviews.Add(review);

            return Task.FromResult(new CreateReviewOutcome(CreateReviewStatus.Created, review));
        }
    }

    /// <summary>Approved is public; pending is visible to its author; hidden is never visible.</summary>
    private bool IsVisible(ReviewResponse review) => review.ModerationStatus switch
    {
        ModerationStatus.Approved => true,
        ModerationStatus.Pending => review.ReviewerId == user.Id,
        _ => false
    };

    private static bool BelongsTo(ReviewResponse review, string slug) =>
        string.Equals(review.DogSlug, slug, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(review.OwnerSlug, slug, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Runs the annotations on <see cref="CreateReviewRequest"/>, so the rules live in one place and the
    /// mock rejects exactly what the API's model binding would.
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
