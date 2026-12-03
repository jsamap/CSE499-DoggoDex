using DoggoDex.Shared.Profiles;
using DoggoDex.Web.Api;

namespace DoggoDex.Web.Tests.Testing;

/// <summary>
/// An <see cref="IOwnerApi"/> that behaves like the API for the two states that matter — no owner profile yet,
/// and one that already exists — and remembers what the page asked it to do.
/// </summary>
internal sealed class FakeOwnerApi : IOwnerApi
{
    public List<OwnerUpsertRequest> Creates { get; } = [];

    public List<OwnerUpsertRequest> Updates { get; } = [];

    public int Reads { get; private set; }

    /// <summary>What <c>GET api/owners/me</c> answers. A new account gets the API's 404, hence the default.</summary>
    public AccountOutcome<OwnerResponse> MineResult { get; set; } =
        new(AccountOutcomeStatus.NotFound);

    /// <summary>When set, a create/update answers this instead of succeeding — the API's own message and all.</summary>
    public AccountOutcome<OwnerResponse>? SaveResult { get; set; }

    public Task<AccountOutcome<OwnerResponse>> GetMineAsync(CancellationToken cancellationToken = default)
    {
        Reads++;

        return Task.FromResult(MineResult);
    }

    public Task<AccountOutcome<OwnerResponse>> CreateAsync(
        OwnerUpsertRequest request,
        CancellationToken cancellationToken = default)
    {
        Creates.Add(request);

        if (SaveResult is { } rejected)
        {
            return Task.FromResult(rejected);
        }

        var created = Owner(request.Name, slug: "ada-lovelace");

        // Like the real endpoint: the profile is now the one GET .../me returns.
        MineResult = new AccountOutcome<OwnerResponse>(AccountOutcomeStatus.Saved, created);

        return Task.FromResult(MineResult);
    }

    public Task<AccountOutcome<OwnerResponse>> UpdateAsync(
        OwnerUpsertRequest request,
        CancellationToken cancellationToken = default)
    {
        Updates.Add(request);

        if (SaveResult is { } rejected)
        {
            return Task.FromResult(rejected);
        }

        var updated = Owner(request.Name, slug: MineResult.Value?.Slug ?? "ada-lovelace");

        MineResult = new AccountOutcome<OwnerResponse>(AccountOutcomeStatus.Saved, updated);

        return Task.FromResult(MineResult);
    }

    /// <summary>A published owner profile, shaped like the API's <c>OwnerResponse</c>.</summary>
    public static OwnerResponse Owner(
        string name = "Ada Lovelace",
        string slug = "ada-lovelace",
        string? profilePhotoUrl = null,
        params DogSummaryResponse[] dogs) =>
        new()
        {
            Id = Guid.Parse("11111111-1111-1111-1111-111111111111"),
            UserId = Guid.Parse("22222222-2222-2222-2222-222222222222"),
            Name = name,
            Bio = "Two walks a day.",
            Slug = slug,
            ShareableId = "abc123def456",
            ProfilePhotoUrl = profilePhotoUrl,
            ReviewCount = 0,
            Dogs = [.. dogs]
        };

    /// <summary>A dog as it appears inside <see cref="OwnerResponse.Dogs"/>.</summary>
    public static DogSummaryResponse Dog(
        string name = "Sky",
        string slug = "sky-the-lab",
        Guid? id = null) =>
        new()
        {
            Id = id ?? Guid.Parse("33333333-3333-3333-3333-333333333333"),
            Name = name,
            Breed = "Labrador",
            Age = 4,
            Slug = slug,
            ReviewCount = 0
        };
}
