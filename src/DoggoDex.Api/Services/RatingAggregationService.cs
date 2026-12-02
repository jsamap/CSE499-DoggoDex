using DoggoDex.Api.Infrastructure;
using DoggoDex.Shared.Models;
using Microsoft.EntityFrameworkCore;

namespace DoggoDex.Api.Services;

public class RatingAggregationService(AppDbContext db)
{
    public async Task RecalculateForTargetAsync(Guid? ownerId, Guid? dogId, CancellationToken ct = default)
    {
        if (ownerId.HasValue)
        {
            var owner = await db.Owners.FirstOrDefaultAsync(o => o.Id == ownerId.Value, ct);
            if (owner is not null)
            {
                var approvedReviews = await db.Reviews
                    .AsNoTracking()
                    .Where(r => r.OwnerId == ownerId.Value && r.ModerationStatus == ModerationStatus.Approved)
                    .ToListAsync(ct);

                owner.ReviewCount = approvedReviews.Count;
                owner.AggregateRating = approvedReviews.Count == 0
                    ? 0.00m
                    : Math.Round(
                        approvedReviews.Average(r =>
                            (r.LeashManners + r.NoiseControl + r.SocialReactivity + r.OwnerAttentiveness + r.Cleanliness) / 5.0m),
                        2,
                        MidpointRounding.AwayFromZero);
            }
        }

        if (dogId.HasValue)
        {
            var dog = await db.Dogs.FirstOrDefaultAsync(d => d.Id == dogId.Value, ct);
            if (dog is not null)
            {
                var approvedReviews = await db.Reviews
                    .AsNoTracking()
                    .Where(r => r.DogId == dogId.Value && r.ModerationStatus == ModerationStatus.Approved)
                    .ToListAsync(ct);

                dog.ReviewCount = approvedReviews.Count;
                dog.AggregateRating = approvedReviews.Count == 0
                    ? 0.00m
                    : Math.Round(
                        approvedReviews.Average(r =>
                            (r.LeashManners + r.NoiseControl + r.SocialReactivity + r.OwnerAttentiveness + r.Cleanliness) / 5.0m),
                        2,
                        MidpointRounding.AwayFromZero);
            }
        }
    }
}