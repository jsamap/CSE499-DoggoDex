using DoggoDex.Shared.Profiles;
using DoggoDex.Web.Api;

namespace DoggoDex.Web.Tests.Testing;

/// <summary>
/// An <see cref="IDogApi"/> with one dog in it, which remembers the writes the page asked for. Mutation is
/// applied to the stored dog so a test can assert on what a page saved rather than only that it tried.
/// </summary>
internal sealed class FakeDogApi : IDogApi
{
    public const string DefaultSlug = "sky-the-lab";

    public Guid StoredId { get; } = Guid.Parse("33333333-3333-3333-3333-333333333333");

    /// <summary>Owns <see cref="StoredId"/>; set it to something else to make the dog someone else's.</summary>
    public Guid OwnerId { get; set; } = Guid.Parse("11111111-1111-1111-1111-111111111111");

    public string Name { get; set; } = "Sky";

    public string? Breed { get; set; } = "Labrador";

    public int? Age { get; set; } = 4;

    public string Slug { get; set; } = DefaultSlug;

    /// <summary>The photo the API says this dog has; null is the ordinary "no photo yet" case.</summary>
    public string? ProfilePhotoUrl { get; set; }

    public bool Deleted { get; private set; }

    public List<DogUpsertRequest> Creates { get; } = [];

    public List<DogUpsertRequest> Updates { get; } = [];

    /// <summary>When set, <c>GET api/dogs/{id}</c> answers this instead of the stored dog.</summary>
    public AccountOutcome<DogResponse>? ReadResult { get; set; }

    /// <summary>When set, create/update/remove answer this instead of succeeding.</summary>
    public AccountOutcome<DogResponse>? WriteResult { get; set; }

    public Task<AccountOutcome<DogResponse>> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(
            ReadResult
            ?? (id == StoredId && !Deleted
                ? new AccountOutcome<DogResponse>(AccountOutcomeStatus.Saved, Response())
                : new AccountOutcome<DogResponse>(AccountOutcomeStatus.NotFound)));

    public Task<AccountOutcome<DogResponse>> CreateAsync(
        DogUpsertRequest request,
        CancellationToken cancellationToken = default)
    {
        Creates.Add(request);

        if (WriteResult is { } rejected)
        {
            return Task.FromResult(rejected);
        }

        Name = request.Name;
        Breed = request.Breed;
        Age = request.Age;

        return Task.FromResult(new AccountOutcome<DogResponse>(AccountOutcomeStatus.Saved, Response()));
    }

    public Task<AccountOutcome<DogResponse>> UpdateAsync(
        Guid id,
        DogUpsertRequest request,
        CancellationToken cancellationToken = default)
    {
        Updates.Add(request);

        if (WriteResult is { } rejected)
        {
            return Task.FromResult(rejected);
        }

        Name = request.Name;
        Breed = request.Breed;
        Age = request.Age;

        return Task.FromResult(new AccountOutcome<DogResponse>(AccountOutcomeStatus.Saved, Response()));
    }

    public Task<AccountOutcome<DogResponse>> RemoveAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (WriteResult is { } rejected)
        {
            return Task.FromResult(rejected);
        }

        Deleted = true;

        return Task.FromResult(new AccountOutcome<DogResponse>(AccountOutcomeStatus.Removed));
    }

    private DogResponse Response() => new()
    {
        Id = StoredId,
        OwnerId = OwnerId,
        Name = Name,
        Breed = Breed,
        Age = Age,
        Slug = Slug,
        ShareableId = "def456abc123",
        ProfilePhotoUrl = ProfilePhotoUrl,
        Owner = new OwnerSummaryResponse
        {
            Id = OwnerId,
            Name = "Ada Lovelace",
            Slug = "ada-lovelace"
        }
    };
}
