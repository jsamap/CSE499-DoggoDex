using DoggoDex.Shared.Establishments;

namespace DoggoDex.Web.Api;

/// <summary>
/// The establishment (business) endpoints: the signed-in business's own profile — keyed by "me", so no page
/// handles a user id — and the public lookup the <c>/establishments/{id}</c> page reads.
/// </summary>
/// <remarks>
/// <para>
/// Registering an Establishment account does <b>not</b> create one: <c>POST /api/auth/register</c> stores only
/// the login, and <c>POST /api/establishments</c> is what publishes the business. That is why
/// <see cref="GetMineAsync"/> answering <see cref="AccountOutcomeStatus.NotFound"/> is the normal first-visit
/// state of /profile for a business account.
/// </para>
/// <para>
/// <c>GET api/establishments/{id}</c> is <c>[AllowAnonymous]</c> on <c>EstablishmentsController</c>, unlike the
/// owner and dog lookups: a shared business page opens for a signed-out visitor. This client keeps that
/// difference where it belongs — in the endpoint — and still turns a 401 into
/// <see cref="SignInRequiredException"/>, because a 401 can only mean the <c>…/me</c> calls.
/// </para>
/// </remarks>
public interface IEstablishmentApi
{
    /// <summary>
    /// <c>GET api/establishments/{id}</c> — the public business profile, for anyone. A GUID, because the
    /// entity has no slug (see docs/KNOWN-GAPS.md).
    /// </summary>
    Task<AccountOutcome<EstablishmentResponse>> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// <c>GET api/establishments/me</c> — the signed-in business's profile, or
    /// <see cref="AccountOutcomeStatus.NotFound"/> when the account has not created one yet.
    /// </summary>
    Task<AccountOutcome<EstablishmentResponse>> GetMineAsync(CancellationToken cancellationToken = default);

    /// <summary><c>POST api/establishments</c> — <see cref="AccountOutcomeStatus.Conflict"/> when one already exists.</summary>
    Task<AccountOutcome<EstablishmentResponse>> CreateAsync(
        EstablishmentUpsertRequest request,
        CancellationToken cancellationToken = default);

    /// <summary><c>PUT api/establishments/me</c> — <see cref="AccountOutcomeStatus.NotFound"/> when there is nothing to edit.</summary>
    Task<AccountOutcome<EstablishmentResponse>> UpdateAsync(
        EstablishmentUpsertRequest request,
        CancellationToken cancellationToken = default);
}
