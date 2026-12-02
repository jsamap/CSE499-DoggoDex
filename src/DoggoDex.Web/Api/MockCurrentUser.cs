using DoggoDex.Shared.Models;

namespace DoggoDex.Web.Api;

/// <summary>
/// Stand-in for the signed-in user while there is no sign-in flow (DOG-11). The mock review API uses it the
/// way the real one uses the token's claims: the reviewer id (to recognise your own rows) and the role that
/// decides <see cref="ReviewerType"/>.
/// </summary>
/// <param name="Role">
/// Mirrors the server rule in <c>ReviewsController.MapReviewerType</c>: <see cref="UserRole.Owner"/> stays
/// <see cref="ReviewerType.Owner"/>, <see cref="UserRole.Establishment"/> becomes
/// <see cref="ReviewerType.Business"/>, every other role <see cref="ReviewerType.Community"/>.
/// </param>
public sealed record MockCurrentUser(Guid Id, UserRole Role)
{
    /// <summary>The one fake user every mock session acts as — a community neighbour.</summary>
    public static MockCurrentUser Instance { get; } = new(
        Guid.Parse("e5b0c6a1-9f2d-4c47-8a53-1d0c7f4b2e91"),
        UserRole.Community);

    public ReviewerType ReviewerType => Role switch
    {
        UserRole.Owner => ReviewerType.Owner,
        UserRole.Establishment => ReviewerType.Business,
        _ => ReviewerType.Community
    };
}
