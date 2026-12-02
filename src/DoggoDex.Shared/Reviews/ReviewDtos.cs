using System.ComponentModel.DataAnnotations;
using DoggoDex.Shared.Models;

namespace DoggoDex.Shared.Reviews;

public class CreateReviewRequest
{
    public Guid? OwnerId { get; set; }
    public Guid? DogId { get; set; }

    [Range(1, 5)]
    public int LeashManners { get; set; }

    [Range(1, 5)]
    public int NoiseControl { get; set; }

    [Range(1, 5)]
    public int SocialReactivity { get; set; }

    [Range(1, 5)]
    public int OwnerAttentiveness { get; set; }

    [Range(1, 5)]
    public int Cleanliness { get; set; }

    [StringLength(2000)]
    public string? WrittenFeedback { get; set; }
}

public class UpdateReviewRequest
{
    [Range(1, 5)]
    public int LeashManners { get; set; }

    [Range(1, 5)]
    public int NoiseControl { get; set; }

    [Range(1, 5)]
    public int SocialReactivity { get; set; }

    [Range(1, 5)]
    public int OwnerAttentiveness { get; set; }

    [Range(1, 5)]
    public int Cleanliness { get; set; }

    [StringLength(2000)]
    public string? WrittenFeedback { get; set; }
}

public class ReviewResponse
{
    public Guid Id { get; set; }
    public Guid ReviewerId { get; set; }
    public ReviewerType ReviewerType { get; set; }
    public Guid? OwnerId { get; set; }
    public Guid? DogId { get; set; }

    public int LeashManners { get; set; }
    public int NoiseControl { get; set; }
    public int SocialReactivity { get; set; }
    public int OwnerAttentiveness { get; set; }
    public int Cleanliness { get; set; }

    /// <summary>Computed average (1.00 - 5.00) across the five category ratings.</summary>
    public decimal OverallRating { get; set; }

    public string? WrittenFeedback { get; set; }
    public DateTime CreatedAt { get; set; }
    public ModerationStatus ModerationStatus { get; set; }
}