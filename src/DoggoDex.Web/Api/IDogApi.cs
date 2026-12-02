using DoggoDex.Shared.Profiles;

namespace DoggoDex.Web.Api;

/// <summary>
/// The dog endpoints the account pages need: reading one dog (for /profile/dogs/{id} and the legacy
/// /dogs/{id} redirect) and creating, editing and removing your own.
/// </summary>
/// <remarks>
/// The API owns the rules: <c>POST api/dogs</c> answers 400 "Create an owner profile before adding a dog."
/// when the account has no owner profile, and PUT/DELETE answer 403 for a dog that belongs to someone else.
/// This interface passes those answers through as <see cref="AccountOutcome{T}"/> rather than re-checking them,
/// so there is one authority on who may change what.
/// </remarks>
public interface IDogApi
{
    /// <summary><c>GET api/dogs/{id}</c> — anonymous on the API; <see cref="AccountOutcomeStatus.NotFound"/> for an unknown id.</summary>
    Task<AccountOutcome<DogResponse>> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary><c>POST api/dogs</c> — the owner profile comes from the token, never from the form.</summary>
    Task<AccountOutcome<DogResponse>> CreateAsync(
        DogUpsertRequest request,
        CancellationToken cancellationToken = default);

    /// <summary><c>PUT api/dogs/{id}</c> — 403 when the dog is not the caller's.</summary>
    Task<AccountOutcome<DogResponse>> UpdateAsync(
        Guid id,
        DogUpsertRequest request,
        CancellationToken cancellationToken = default);

    /// <summary><c>DELETE api/dogs/{id}</c> — 204, or 403 when the dog is not the caller's.</summary>
    Task<AccountOutcome<DogResponse>> RemoveAsync(Guid id, CancellationToken cancellationToken = default);
}
