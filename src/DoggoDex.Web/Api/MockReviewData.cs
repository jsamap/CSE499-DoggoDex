using DoggoDex.Shared.Models;
using DoggoDex.Shared.Reviews;

namespace DoggoDex.Web.Api;

/// <summary>
/// In-memory reviews for develop-against-mocks work. Scores and comments are the ones in
/// <c>DoggoDex.Api/Infrastructure/DbSeeder.cs</c>, so a mock profile page tells the same story the
/// seeded API does, and the approved rows add up to the <c>AverageRating</c>/<c>ReviewCount</c> that
/// <see cref="MockProfileData"/> already publishes:
/// <list type="bullet">
/// <item>Sky — 2 approved (5.0 and 4.8) → 4.9 · 2, matching the seeder's <c>AggregateRating 4.90</c>.</item>
/// <item>Jared Samayoa — 2 approved (5.0 and 4.8) → 4.9 · 2.</item>
/// <item>Camila Reyes — 1 approved (3.6) → 3.6 · 1, plus one pending review written by the fake
/// current user so the "awaiting moderation" badge has something to render.</item>
/// <item>Luna — 1 approved (2.8) → 2.8 · 1; Max — 1 approved (4.6) → 4.6 · 1.</item>
/// <item>Priya Nair and Mochi — nothing, so the empty state stays reachable.</item>
/// </list>
/// Two hidden rows are seeded too; they exist only to prove the API never leaks them.
/// </summary>
public static class MockReviewData
{
    public static IReadOnlyList<ReviewResponse> Reviews { get; } =
    [
        // Sky (dog, owner jared-samayoa-vuq3b) — seeder scenarios A and B, then a hidden row.
        Approved("11111111-1111-4111-8111-111111111101", BarkingLotCafe, "Barking Lot Café",
            ReviewerType.Business, "sky-5jbsr", targetsDog: true, daysAgo: 10, 5, 5, 5, 5, 5,
            "Sky settled right under the table on the patio. Quiet, clean, and super polite around staff."),
        Approved("11111111-1111-4111-8111-111111111102", Camila, "Camila Reyes",
            ReviewerType.Owner, "sky-5jbsr", targetsDog: true, daysAgo: 5, 5, 4, 5, 5, 5,
            "Met Sky at the local park—great recall and very friendly with smaller dogs."),
        Hidden("11111111-1111-4111-8111-111111111103", SpamBot, "Spam Bot",
            "sky-5jbsr", targetsDog: true, daysAgo: 12, 1, 1, 1, 1, 1,
            "Spam test entry hidden by admin."),

        // Jared Samayoa (owner) — seeder scenario C plus an owner-to-owner review, and a hidden row.
        Approved("11111111-1111-4111-8111-111111111104", PawsInnHotel, "Paws Inn Hotel",
            ReviewerType.Business, "jared-samayoa-vuq3b", targetsDog: false, daysAgo: 8, 5, 5, 5, 5, 5,
            "Jared followed all hotel pet guidelines, kept his dog leashed in the lobby, and left the suite spotless."),
        Approved("11111111-1111-4111-8111-111111111105", Priya, "Priya Nair",
            ReviewerType.Owner, "jared-samayoa-vuq3b", targetsDog: false, daysAgo: 3, 5, 5, 4, 5, 5,
            "Easy to coordinate with at the dog run, and Sky is always under voice control."),
        Hidden("11111111-1111-4111-8111-111111111106", SpamBot, "Spam Bot",
            "jared-samayoa-vuq3b", targetsDog: false, daysAgo: 12, 1, 1, 1, 1, 1,
            "Spam test entry hidden by admin."),

        // Camila Reyes (owner) — one approved, and the fake current user's pending review (scenario F).
        Approved("11111111-1111-4111-8111-111111111107", BarkingLotCafe, "Barking Lot Café",
            ReviewerType.Business, "camila-reyes-vvk7c", targetsDog: false, daysAgo: 6, 4, 4, 4, 3, 3,
            "Camila called ahead, kept Luna in the courtyard and cleaned up before leaving."),
        Pending("11111111-1111-4111-8111-111111111108", MockCurrentUser.Instance.Id, "Alex Neighbor",
            "camila-reyes-vvk7c", targetsDog: false, hoursAgo: 6, 2, 2, 2, 1, 2,
            "This review has been flagged for moderator verification."),

        // Luna and Max — seeder scenarios E and D.
        Approved("11111111-1111-4111-8111-111111111109", BarkingLotCafe, "Barking Lot Café",
            ReviewerType.Business, "luna-p54ap", targetsDog: true, daysAgo: 2, 3, 2, 3, 3, 3,
            "Luna barked continuously whenever waiters walked past the patio gate."),
        Approved("11111111-1111-4111-8111-111111111110", Jared, "Jared Samayoa",
            ReviewerType.Owner, "max-golden-x7k2m", targetsDog: true, daysAgo: 4, 5, 5, 4, 5, 4,
            "Max is a gentle giant on the trails.")
    ];

    private static readonly Guid BarkingLotCafe = Guid.Parse("3f6d5b21-7c84-4a2e-9b1d-6e0a4c8f5d32");
    private static readonly Guid PawsInnHotel = Guid.Parse("b8e4a7c9-2d31-4f6a-8c05-9a7b3e1d6f40");
    private static readonly Guid SpamBot = Guid.Parse("d0f7c2a4-6b19-4e83-a5d7-2c8f9b1e4a76");

    // Reviewer ids reused from the profile set so click-throughs read consistently.
    private static readonly Guid Jared = Guid.Parse("8a2d829b-1752-41b8-812f-b09ee5138378");
    private static readonly Guid Camila = Guid.Parse("0a27f496-8d7a-4723-b1a9-667156b6294a");
    private static readonly Guid Priya = Guid.Parse("c4e1a7d3-5b62-4f80-9a17-2e6d8f0b3c41");

    private static ReviewResponse Approved(
        string id, Guid reviewerId, string reviewerName, ReviewerType type, string slug, bool targetsDog,
        int daysAgo, int leash, int noise, int social, int attentive, int clean, string feedback) =>
        Row(id, reviewerId, reviewerName, type, slug, targetsDog, DateTime.UtcNow.AddDays(-daysAgo),
            ModerationStatus.Approved, leash, noise, social, attentive, clean, feedback);

    private static ReviewResponse Pending(
        string id, Guid reviewerId, string reviewerName, string slug, bool targetsDog,
        int hoursAgo, int leash, int noise, int social, int attentive, int clean, string feedback) =>
        Row(id, reviewerId, reviewerName, ReviewerType.Community, slug, targetsDog,
            DateTime.UtcNow.AddHours(-hoursAgo), ModerationStatus.Pending,
            leash, noise, social, attentive, clean, feedback);

    private static ReviewResponse Hidden(
        string id, Guid reviewerId, string reviewerName, string slug, bool targetsDog,
        int daysAgo, int leash, int noise, int social, int attentive, int clean, string feedback) =>
        Row(id, reviewerId, reviewerName, ReviewerType.Community, slug, targetsDog,
            DateTime.UtcNow.AddDays(-daysAgo), ModerationStatus.Hidden,
            leash, noise, social, attentive, clean, feedback);

    private static ReviewResponse Row(
        string id, Guid reviewerId, string reviewerName, ReviewerType type, string slug, bool targetsDog,
        DateTime createdAt, ModerationStatus status,
        int leash, int noise, int social, int attentive, int clean, string feedback) =>
        new()
        {
            Id = Guid.Parse(id),
            ReviewerId = reviewerId,
            ReviewerDisplayName = reviewerName,
            ReviewerType = type,
            OwnerSlug = targetsDog ? null : slug,
            DogSlug = targetsDog ? slug : null,
            LeashManners = leash,
            NoiseControl = noise,
            SocialReactivity = social,
            OwnerAttentiveness = attentive,
            Cleanliness = clean,
            WrittenFeedback = feedback,
            CreatedAt = createdAt,
            ModerationStatus = status
        };
}
