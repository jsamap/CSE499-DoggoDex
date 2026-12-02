using DoggoDex.Api.Auth;
using DoggoDex.Api.Infrastructure;
using DoggoDex.Api.Models;
using DoggoDex.Api.Services;
using DoggoDex.Shared.Models;
using DoggoDex.Shared.Reviews;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DoggoDex.Api.Controllers;

[ApiController]
[Route("api/reviews")]
public class ReviewsController(AppDbContext db, RatingAggregationService ratings) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IEnumerable<ReviewResponse>>> GetReviews(
        [FromQuery] Guid? ownerId,
        [FromQuery] Guid? dogId,
        CancellationToken ct)
    {
        var query = db.Reviews
            .AsNoTracking()
            .Where(r => r.ModerationStatus == ModerationStatus.Approved);

        if (ownerId.HasValue)
            query = query.Where(r => r.OwnerId == ownerId.Value);

        if (dogId.HasValue)
            query = query.Where(r => r.DogId == dogId.Value);

        var reviews = await query
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync(ct);

        return Ok(reviews.Select(ToResponse));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ReviewResponse>> GetById(Guid id, CancellationToken ct)
    {
        var review = await db.Reviews.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
        if (review is null)
            return NotFound();

        if (review.ModerationStatus != ModerationStatus.Approved &&
            (!User.Identity?.IsAuthenticated == true || review.ReviewerId != User.GetUserId()))
        {
            return NotFound();
        }

        return Ok(ToResponse(review));
    }

    [HttpPost]
    [Authorize]
    public async Task<ActionResult<ReviewResponse>> Create([FromBody] CreateReviewRequest request, CancellationToken ct)
    {
        var hasOwner = request.OwnerId.HasValue;
        var hasDog = request.DogId.HasValue;

        if (hasOwner == hasDog)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Invalid review target",
                Detail = "Provide either OwnerId or DogId, but not both."
            });
        }

        var userId = User.GetUserId();
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
            return Unauthorized();

        if (request.OwnerId.HasValue)
        {
            var owner = await db.Owners
                .AsNoTracking()
                .FirstOrDefaultAsync(o => o.Id == request.OwnerId.Value, ct);

            if (owner is null)
                return NotFound(new ProblemDetails { Title = "Owner not found." });

            if (owner.UserId == userId)
                return BadRequest(new ProblemDetails { Title = "You cannot review your own owner profile." });

            var alreadyReviewed = await db.Reviews
                .AnyAsync(r => r.ReviewerId == userId && r.OwnerId == request.OwnerId.Value, ct);
            if (alreadyReviewed)
                return Conflict(new ProblemDetails { Title = "You have already submitted a review for this owner." });
        }
        else if (request.DogId.HasValue)
        {
            var dog = await db.Dogs
                .AsNoTracking()
                .Include(d => d.Owner)
                .FirstOrDefaultAsync(d => d.Id == request.DogId.Value, ct);

            if (dog is null)
                return NotFound(new ProblemDetails { Title = "Dog not found." });

            if (dog.Owner is not null && dog.Owner.UserId == userId)
                return BadRequest(new ProblemDetails { Title = "You cannot review your own dog." });

            var alreadyReviewed = await db.Reviews
                .AnyAsync(r => r.ReviewerId == userId && r.DogId == request.DogId.Value, ct);
            if (alreadyReviewed)
                return Conflict(new ProblemDetails { Title = "You have already submitted a review for this dog." });
        }

        var review = new Review
        {
            ReviewerId = userId,
            ReviewerType = MapReviewerType(user.Role),
            OwnerId = request.OwnerId,
            DogId = request.DogId,
            LeashManners = request.LeashManners,
            NoiseControl = request.NoiseControl,
            SocialReactivity = request.SocialReactivity,
            OwnerAttentiveness = request.OwnerAttentiveness,
            Cleanliness = request.Cleanliness,
            WrittenFeedback = string.IsNullOrWhiteSpace(request.WrittenFeedback) ? null : request.WrittenFeedback.Trim(),
            ModerationStatus = ModerationStatus.Approved
        };

        db.Reviews.Add(review);

        try
        {
            await db.SaveChangesAsync(ct);
            await ratings.RecalculateForTargetAsync(review.OwnerId, review.DogId, ct);
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Conflict(new ProblemDetails { Title = "A review for this target already exists." });
        }

        var response = ToResponse(review);
        return CreatedAtAction(nameof(GetById), new { id = review.Id }, response);
    }

    [HttpPut("{id:guid}")]
    [Authorize]
    public async Task<ActionResult<ReviewResponse>> Update(Guid id, [FromBody] UpdateReviewRequest request, CancellationToken ct)
    {
        var review = await db.Reviews.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (review is null)
            return NotFound();

        var userId = User.GetUserId();
        if (review.ReviewerId != userId)
            return Forbid();

        review.LeashManners = request.LeashManners;
        review.NoiseControl = request.NoiseControl;
        review.SocialReactivity = request.SocialReactivity;
        review.OwnerAttentiveness = request.OwnerAttentiveness;
        review.Cleanliness = request.Cleanliness;
        review.WrittenFeedback = string.IsNullOrWhiteSpace(request.WrittenFeedback) ? null : request.WrittenFeedback.Trim();

        await db.SaveChangesAsync(ct);
        await ratings.RecalculateForTargetAsync(review.OwnerId, review.DogId, ct);
        await db.SaveChangesAsync(ct);

        return Ok(ToResponse(review));
    }

    [HttpDelete("{id:guid}")]
    [Authorize]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var review = await db.Reviews.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (review is null)
            return NotFound();

        var userId = User.GetUserId();
        if (review.ReviewerId != userId)
            return Forbid();

        var ownerId = review.OwnerId;
        var dogId = review.DogId;

        db.Reviews.Remove(review);
        await db.SaveChangesAsync(ct);
        await ratings.RecalculateForTargetAsync(ownerId, dogId, ct);
        await db.SaveChangesAsync(ct);

        return NoContent();
    }

    private static ReviewerType MapReviewerType(UserRole role) => role switch
    {
        UserRole.Owner => ReviewerType.Owner,
        UserRole.Establishment => ReviewerType.Business,
        _ => ReviewerType.Community
    };

    private static ReviewResponse ToResponse(Review r)
    {
        var avg = Math.Round(
            (r.LeashManners + r.NoiseControl + r.SocialReactivity + r.OwnerAttentiveness + r.Cleanliness) / 5.0m,
            2,
            MidpointRounding.AwayFromZero);

        return new ReviewResponse
        {
            Id = r.Id,
            ReviewerId = r.ReviewerId,
            ReviewerType = r.ReviewerType,
            OwnerId = r.OwnerId,
            DogId = r.DogId,
            LeashManners = r.LeashManners,
            NoiseControl = r.NoiseControl,
            SocialReactivity = r.SocialReactivity,
            OwnerAttentiveness = r.OwnerAttentiveness,
            Cleanliness = r.Cleanliness,
            OverallRating = avg,
            WrittenFeedback = r.WrittenFeedback,
            CreatedAt = r.CreatedAt,
            ModerationStatus = r.ModerationStatus
        };
    }
}