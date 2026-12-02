using DoggoDex.Shared.Models;
using DoggoDex.Shared.Reviews;

namespace DoggoDex.Web.Api;

/// <summary>
/// In-memory reviews for develop-against-mocks work, keyed by the same owner and dog ids as
/// <see cref="MockProfileData"/> because that is how the real endpoint is queried
/// (<c>GET api/reviews?ownerId=</c> / <c>?dogId=</c>). Scores and comments are the ones in
/// <c>DoggoDex.Api/Infrastructure/DbSeeder.cs</c>, so a mock profile page tells the same story the seeded API
/// does, and the approved rows add up to the <c>AverageRating</c>/<c>ReviewCount</c> that
/// <see cref="MockProfileData"/> publishes:
/// <list type="bullet">
/// <item>Sky — 2 approved (5.0 and 4.8) → 4.9 · 2, matching the seeder's <c>AggregateRating 4.90</c>.</item>
/// <item>Jared Samayoa — 2 approved (5.0 and 4.8) → 4.9 · 2.</item>
/// <item>Camila Reyes — 1 approved (3.6) → 3.6 · 1, plus one pending review written by the fake current
/// user so the "awaiting moderation" badge has something to render.</item>
/// <item>Luna — 1 approved (2.8) → 2.8 · 1; Max — 1 approved (4.6) → 4.6 · 1.</item>
/// <item>Priya Nair and Mochi — nothing, so the empty state stays reachable.</item>
/// </list>
/// Two hidden rows are seeded too; they exist only to prove the API never leaks them.
/// </summary>
public static class MockReviewData
{
    // Declared before Reviews on purpose: static initializers run in textual order, so these have to
    // be assigned before the seed rows below dereference them.
    // Reviewer accounts, reused so click-throughs read consistently.
    private static readonly Guid BarkingLotCafe = Guid.Parse("3f6d5b21-7c84-4a2e-9b1d-6e0a4c8f5d32");
    private static readonly Guid PawsInnHotel = Guid.Parse("b8e4a7c9-2d31-4f6a-8c05-9a7b3e1d6f40");
    private static readonly Guid SpamBot = Guid.Parse("d0f7c2a4-6b19-4e83-a5d7-2c8f9b1e4a76");

    // Targets: the profile ids from MockProfileData, i.e. what ProfileLookupResponse.Id carries.
    private static readonly Guid Jared = Guid.Parse("8a2d829b-1752-41b8-812f-b09ee5138378");
    private static readonly Guid Camila = Guid.Parse("0a27f496-8d7a-4723-b1a9-667156b6294a");
    private static readonly Guid Priya = Guid.Parse("c4e1a7d3-5b62-4f80-9a17-2e6d8f0b3c41");
    private static readonly Guid Sky = Guid.Parse("2beb0f29-163f-4c37-8448-f82e4f3d026f");
    private static readonly Guid Luna = Guid.Parse("87b5aa5f-935b-4c20-abc0-2859d140d9f6");
    private static readonly Guid Max = Guid.Parse("1d7b9a54-6c02-4b8e-8f31-7a90c5e2b6d8");

    public static IReadOnlyList<ReviewResponse> Reviews { get; } =
    [
        // Sky (dog) — seeder scenarios A and B, then a hidden row.
        Approved("11111111-1111-4111-8111-111111111101", BarkingLotCafe, ReviewerType.Business,
            5, 5, 5, 5, 5, "Sky settled right under the table on the patio. Quiet, clean, and super polite around staff.",
            dogId: Sky, daysAgo: 10),
        Approved("11111111-1111-4111-8111-111111111102", Camila, ReviewerType.Owner,
            5, 4, 5, 5, 5, "Met Sky at the local park—great recall and very friendly with smaller dogs.",
            dogId: Sky, daysAgo: 5),
        Hidden("11111111-1111-4111-8111-111111111103", SpamBot,
            1, 1, 1, 1, 1, "Spam test entry hidden by admin.", dogId: Sky, daysAgo: 12),

        // Jared Samayoa (owner) — seeder scenario C plus an owner-to-owner review, and a hidden row.
        Approved("11111111-1111-4111-8111-111111111104", PawsInnHotel, ReviewerType.Business,
            5, 5, 5, 5, 5, "Jared followed all hotel pet guidelines, kept his dog leashed in the lobby, and left the suite spotless.",
            ownerId: Jared, daysAgo: 8),
        Approved("11111111-1111-4111-8111-111111111105", Priya, ReviewerType.Owner,
            5, 5, 4, 5, 5, "Easy to coordinate with at the dog run, and Sky is always under voice control.",
            ownerId: Jared, daysAgo: 3),
        Hidden("11111111-1111-4111-8111-111111111106", SpamBot,
            1, 1, 1, 1, 1, "Spam test entry hidden by admin.", ownerId: Jared, daysAgo: 12),

        // Camila Reyes (owner) — one approved, and the fake current user's pending review (scenario F).
        Approved("11111111-1111-4111-8111-111111111107", BarkingLotCafe, ReviewerType.Business,
            4, 4, 4, 3, 3, "Camila called ahead, kept Luna in the courtyard and cleaned up before leaving.",
            ownerId: Camila, daysAgo: 6),
        Pending("11111111-1111-4111-8111-111111111108", MockCurrentUser.Instance.Id,
            2, 2, 2, 1, 2, "This review has been flagged for moderator verification.",
            ownerId: Camila, hoursAgo: 6),

        // Luna and Max — seeder scenarios E and D.
        Approved("11111111-1111-4111-8111-111111111109", BarkingLotCafe, ReviewerType.Business,
            3, 2, 3, 3, 3, "Luna barked continuously whenever waiters walked past the patio gate.",
            dogId: Luna, daysAgo: 2),
        Approved("11111111-1111-4111-8111-111111111110", Jared, ReviewerType.Owner,
            5, 5, 4, 5, 4, "Max is a gentle giant on the trails.", dogId: Max, daysAgo: 4)
    ];

    private static ReviewResponse Approved(
        string id, Guid reviewerId, ReviewerType type,
        int leash, int noise, int social, int attentive, int clean, string feedback,
        Guid? ownerId = null, Guid? dogId = null, int daysAgo = 0) =>
        Row(id, reviewerId, type, ownerId, dogId, DateTime.UtcNow.AddDays(-daysAgo),
            ModerationStatus.Approved, leash, noise, social, attentive, clean, feedback);

    private static ReviewResponse Pending(
        string id, Guid reviewerId,
        int leash, int noise, int social, int attentive, int clean, string feedback,
        Guid? ownerId = null, Guid? dogId = null, int hoursAgo = 0) =>
        Row(id, reviewerId, ReviewerType.Community, ownerId, dogId, DateTime.UtcNow.AddHours(-hoursAgo),
            ModerationStatus.Pending, leash, noise, social, attentive, clean, feedback);

    private static ReviewResponse Hidden(
        string id, Guid reviewerId,
        int leash, int noise, int social, int attentive, int clean, string feedback,
        Guid? ownerId = null, Guid? dogId = null, int daysAgo = 0) =>
        Row(id, reviewerId, ReviewerType.Community, ownerId, dogId, DateTime.UtcNow.AddDays(-daysAgo),
            ModerationStatus.Hidden, leash, noise, social, attentive, clean, feedback);

    private static ReviewResponse Row(
        string id, Guid reviewerId, ReviewerType type, Guid? ownerId, Guid? dogId, DateTime createdAt,
        ModerationStatus status, int leash, int noise, int social, int attentive, int clean, string feedback) =>
        new()
        {
            Id = Guid.Parse(id),
            ReviewerId = reviewerId,
            ReviewerType = type,
            OwnerId = ownerId,
            DogId = dogId,
            LeashManners = leash,
            NoiseControl = noise,
            SocialReactivity = social,
            OwnerAttentiveness = attentive,
            Cleanliness = clean,
            OverallRating = Overall(leash, noise, social, attentive, clean),
            WrittenFeedback = feedback,
            CreatedAt = createdAt,
            ModerationStatus = status
        };

    /// <summary>Same rounding as <c>ReviewsController.ToResponse</c>, so mock and real agree to the cent.</summary>
    private static decimal Overall(int leash, int noise, int social, int attentive, int clean) =>
        Math.Round((leash + noise + social + attentive + clean) / 5.0m, 2, MidpointRounding.AwayFromZero);
}
