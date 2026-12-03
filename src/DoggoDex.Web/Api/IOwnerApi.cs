using DoggoDex.Shared.Profiles;

namespace DoggoDex.Web.Api;

/// <summary>
/// The owner-profile endpoints the account page needs, all of them keyed by "me" — the API derives the user
/// from the bearer token, so no page ever handles a user id.
/// </summary>
/// <remarks>
/// Registering an Owner account does <b>not</b> create an owner profile: <c>POST /api/auth/register</c> stores
/// only the login, and <c>POST /api/owners</c> is what publishes the owner (and, with it, a public page and the
/// right to add dogs). That is why <see cref="GetMineAsync"/> answering <see cref="AccountOutcomeStatus.NotFound"/>
/// is the normal first-visit state of /profile, not an error.
/// </remarks>
public interface IOwnerApi
{
    /// <summary>
    /// <c>GET api/owners/me</c> — the signed-in owner's profile and its dogs, or
    /// <see cref="AccountOutcomeStatus.NotFound"/> when the account has not created one yet.
    /// </summary>
    Task<AccountOutcome<OwnerResponse>> GetMineAsync(CancellationToken cancellationToken = default);

    /// <summary><c>POST api/owners</c> — <see cref="AccountOutcomeStatus.Conflict"/> when one already exists.</summary>
    Task<AccountOutcome<OwnerResponse>> CreateAsync(
        OwnerUpsertRequest request,
        CancellationToken cancellationToken = default);

    /// <summary><c>PUT api/owners/me</c> — <see cref="AccountOutcomeStatus.NotFound"/> when there is nothing to edit.</summary>
    Task<AccountOutcome<OwnerResponse>> UpdateAsync(
        OwnerUpsertRequest request,
        CancellationToken cancellationToken = default);
}
