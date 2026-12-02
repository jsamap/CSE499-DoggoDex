using DoggoDex.Shared.Reviews;

namespace DoggoDex.Web.Reviews;

/// <summary>
/// One scored dimension of a review. <see cref="Key"/> is the JSON property name, <see cref="Score"/>
/// reads it off a review so a DTO rename breaks the build instead of silently showing a blank bar, and
/// <see cref="Read"/>/<see cref="Write"/> do the same for the submission form's request body.
/// </summary>
public sealed record RatingMetric(
    string Key,
    string Label,
    string Hint,
    Func<ReviewResponse, int> Score,
    Func<CreateReviewRequest, int> Read,
    Action<CreateReviewRequest, int> Write);

/// <summary>
/// THE definition of the rating metrics: count, order, names, hints and which score each one reads or
/// writes. The review form, the per-metric averages and every card iterate this list, so adding,
/// renaming, reordering or dropping a metric is a one-file change — nothing else hard-codes five.
/// </summary>
/// <remarks>
/// The metric set is being confirmed with Jared. If a metric is dropped from the API contract, delete
/// its entry here and its property in <see cref="ReviewResponse"/>/<see cref="CreateReviewRequest"/>; if
/// one is added, add it in the same places. Labels are display text only — the API never sees them.
/// </remarks>
public static class RatingMetrics
{
    /// <summary>Highest score a metric can take; the form and the bars derive their scale from this.</summary>
    public const int Max = 5;

    public static IReadOnlyList<RatingMetric> All { get; } =
    [
        new("leashManners", "Leash manners", "Walks calmly on a lead and does not pull.",
            review => review.LeashManners,
            request => request.LeashManners,
            (request, score) => request.LeashManners = score),
        new("noiseControl", "Noise control", "Barking, whining and howling around people or other dogs.",
            review => review.NoiseControl,
            request => request.NoiseControl,
            (request, score) => request.NoiseControl = score),
        new("socialReactivity", "Social reactivity", "Behaviour around other dogs, strangers and busy places.",
            review => review.SocialReactivity,
            request => request.SocialReactivity,
            (request, score) => request.SocialReactivity = score),
        new("ownerAttentiveness", "Owner attentiveness", "The owner watches, corrects and cleans up after the dog.",
            review => review.OwnerAttentiveness,
            request => request.OwnerAttentiveness,
            (request, score) => request.OwnerAttentiveness = score),
        new("cleanliness", "Cleanliness", "Mess, shedding and hygiene during the visit.",
            review => review.Cleanliness,
            request => request.Cleanliness,
            (request, score) => request.Cleanliness = score)
    ];

    /// <summary>Number of metrics — always <see cref="All"/>.Count, never a literal.</summary>
    public static int Count => All.Count;

    /// <summary>
    /// Mean of one metric across <paramref name="reviews"/>, or null when there are none to average.
    /// </summary>
    public static double? Average(IEnumerable<ReviewResponse> reviews, RatingMetric metric)
    {
        var scores = reviews.Select(metric.Score).ToList();

        return scores.Count == 0 ? null : Math.Round(scores.Average(), 1);
    }

    /// <summary>
    /// Mean of every metric across <paramref name="reviews"/> — the overall score of a single review,
    /// or of a page of them. Null when there is nothing to average.
    /// </summary>
    public static double? Overall(IEnumerable<ReviewResponse> reviews)
    {
        var all = reviews.ToList();

        if (all.Count == 0)
        {
            return null;
        }

        var total = All.Sum(metric => all.Sum(metric.Score));

        return Math.Round(total / (double)(all.Count * Count), 1);
    }
}
