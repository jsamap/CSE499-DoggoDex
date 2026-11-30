using System.ComponentModel.DataAnnotations;
using DoggoDex.Shared.Models;

namespace DoggoDex.Shared.Reviews;

/// <summary>
/// One review as the API returns it. Mirrors <c>DoggoDex.Api.Models.Review</c> field for field.
/// </summary>
/// <remarks>
/// ASSUMED CONTRACT, PENDING JARED (DOG-18..20). This file only exists because the web project needs
/// the shape before the review endpoints are merged; it is the single place to reconcile when they
/// land. Assumptions agreed for the mock layer:
/// <list type="bullet">
/// <item>Enums are strings in JSON (<c>"Business"</c>, <c>"Approved"</c>).</item>
/// <item><see cref="ReviewerType"/> is decided by the server from the reviewer's role.</item>
/// <item>Only approved reviews are returned, newest first, except that an author also sees their own
/// pending review. Hidden reviews are never returned.</item>
/// </list>
/// </remarks>
public class ReviewResponse
{
    public Guid Id { get; set; }

    /// <summary>Who wrote it; the UI compares this with the signed-in user to badge own reviews.</summary>
    public Guid ReviewerId { get; set; }

    /// <summary>Display name shown in the list (owner name, establishment name or e-mail alias).</summary>
    public string ReviewerDisplayName { get; set; } = "";

    public ReviewerType ReviewerType { get; set; }

    /// <summary>Set when the review targets an owner profile.</summary>
    public string? OwnerSlug { get; set; }

    /// <summary>Set when the review targets a dog profile.</summary>
    public string? DogSlug { get; set; }

    public int LeashManners { get; set; }

    public int NoiseControl { get; set; }

    public int SocialReactivity { get; set; }

    public int OwnerAttentiveness { get; set; }

    public int Cleanliness { get; set; }

    /// <summary>Set when the reviewer left a comment.</summary>
    public string? WrittenFeedback { get; set; }

    public DateTime CreatedAt { get; set; }

    public ModerationStatus ModerationStatus { get; set; }
}

/// <summary>
/// Body of <c>POST /api/profiles/{slug}/reviews</c>. Intentionally has no reviewer or type field:
/// the server derives both from the bearer token (Establishment role becomes
/// <see cref="ReviewerType.Business"/>, everything else <see cref="ReviewerType.Community"/>).
/// </summary>
/// <remarks>ASSUMED CONTRACT, PENDING JARED (DOG-18..20).</remarks>
public class CreateReviewRequest
{
    [Range(1, 5, ErrorMessage = "Leash manners must be 1-5.")]
    public int LeashManners { get; set; }

    [Range(1, 5, ErrorMessage = "Noise control must be 1-5.")]
    public int NoiseControl { get; set; }

    [Range(1, 5, ErrorMessage = "Social reactivity must be 1-5.")]
    public int SocialReactivity { get; set; }

    [Range(1, 5, ErrorMessage = "Owner attentiveness must be 1-5.")]
    public int OwnerAttentiveness { get; set; }

    [Range(1, 5, ErrorMessage = "Cleanliness must be 1-5.")]
    public int Cleanliness { get; set; }

    [MaxLength(1000, ErrorMessage = "Feedback must be 1000 characters or fewer.")]
    public string? WrittenFeedback { get; set; }
}
