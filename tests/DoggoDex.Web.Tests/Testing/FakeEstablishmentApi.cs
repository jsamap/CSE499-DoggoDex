using DoggoDex.Shared.Establishments;
using DoggoDex.Web.Api;

namespace DoggoDex.Web.Tests.Testing;

/// <summary>
/// An <see cref="IEstablishmentApi"/> that behaves like <c>EstablishmentsController</c> for the states a page
/// hits: no business profile yet (the API's 404), one that exists, and an id the public page cannot resolve.
/// </summary>
/// <remarks>
/// The stored profile is keyed by id, because the public page asks for one by id and the editor asks for
/// "mine": both have to agree, or the test would not catch a page that shows one business's details under
/// another business's address.
/// </remarks>
internal sealed class FakeEstablishmentApi : IEstablishmentApi
{
    public Guid StoredId { get; } = Guid.Parse("44444444-4444-4444-4444-444444444444");

    /// <summary>The account that owns <see cref="StoredId"/>; set it to somebody else's id to make it theirs.</summary>
    public Guid OwnerUserId { get; set; } = Guid.Parse("55555555-5555-5555-5555-555555555555");

    public string Name { get; set; } = "Barking Lot Café";

    public string? PetPolicy { get; set; } = "Dogs welcome on the terrace. Water bowls at the counter.";

    public string? PerksDescription { get; set; } = "A free pup cup for a dog whose owner leaves a review.";

    public string? ProfilePhotoUrl { get; set; }

    public bool Deleted { get; private set; }

    public List<EstablishmentUpsertRequest> Creates { get; } = [];

    public List<EstablishmentUpsertRequest> Updates { get; } = [];

    public List<Guid> Reads { get; } = [];

    public int MineReads { get; private set; }

    /// <summary>What <c>GET api/establishments/me</c> answers. A new business account gets the API's 404.</summary>
    public AccountOutcome<EstablishmentResponse> MineResult { get; set; } = new(AccountOutcomeStatus.NotFound);

    /// <summary>When set, the public lookup answers this instead of the stored profile.</summary>
    public AccountOutcome<EstablishmentResponse>? PublicResult { get; set; }

    /// <summary>When set, create/update answer this instead of succeeding — the API's own message and all.</summary>
    public AccountOutcome<EstablishmentResponse>? SaveResult { get; set; }

    public Task<AccountOutcome<EstablishmentResponse>> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        Reads.Add(id);

        if (PublicResult is { } answer)
        {
            return Task.FromResult(answer);
        }

        return Task.FromResult(
            id == StoredId && !Deleted
                ? new AccountOutcome<EstablishmentResponse>(AccountOutcomeStatus.Saved, Response())
                : new AccountOutcome<EstablishmentResponse>(AccountOutcomeStatus.NotFound));
    }

    public Task<AccountOutcome<EstablishmentResponse>> GetMineAsync(CancellationToken cancellationToken = default)
    {
        MineReads++;

        return Task.FromResult(MineResult);
    }

    public Task<AccountOutcome<EstablishmentResponse>> CreateAsync(
        EstablishmentUpsertRequest request,
        CancellationToken cancellationToken = default)
    {
        Creates.Add(request);

        if (SaveResult is { } rejected)
        {
            return Task.FromResult(rejected);
        }

        Apply(request);

        // Like the real endpoint: the profile is now the one GET .../me returns.
        MineResult = new AccountOutcome<EstablishmentResponse>(AccountOutcomeStatus.Saved, Response());

        return Task.FromResult(MineResult);
    }

    public Task<AccountOutcome<EstablishmentResponse>> UpdateAsync(
        EstablishmentUpsertRequest request,
        CancellationToken cancellationToken = default)
    {
        Updates.Add(request);

        if (SaveResult is { } rejected)
        {
            return Task.FromResult(rejected);
        }

        Apply(request);

        MineResult = new AccountOutcome<EstablishmentResponse>(AccountOutcomeStatus.Saved, Response());

        return Task.FromResult(MineResult);
    }

    /// <summary>The stored profile as a view of this fake, for a test that needs the id it is served at.</summary>
    public EstablishmentResponse Response() => new()
    {
        Id = StoredId,
        UserId = OwnerUserId,
        Name = Name,
        PetPolicy = PetPolicy,
        PerksDescription = PerksDescription,
        ProfilePhotoUrl = ProfilePhotoUrl
    };

    /// <summary>A saved profile as <c>GET api/establishments/me</c> answers it.</summary>
    public AccountOutcome<EstablishmentResponse> Saved() => new(AccountOutcomeStatus.Saved, Response());

    private void Apply(EstablishmentUpsertRequest request)
    {
        Name = request.Name;
        PetPolicy = request.PetPolicy;
        PerksDescription = request.PerksDescription;
        ProfilePhotoUrl = request.ProfilePhotoUrl;
    }
}
