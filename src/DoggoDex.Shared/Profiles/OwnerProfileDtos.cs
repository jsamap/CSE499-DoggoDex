namespace DoggoDex.Shared.Profiles;

public sealed class OwnerUpsertRequest
{
    public string Name { get; set; } = string.Empty;
    public string? Bio { get; set; }
    public string? ProfilePhotoUrl { get; set; }
}

public sealed class OwnerResponse
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Bio { get; set; }
    public string? ProfilePhotoUrl { get; set; }
    public string Slug { get; set; } = string.Empty;
    public string ShareableId { get; set; } = string.Empty;
    public decimal AggregateRating { get; set; }
    public int ReviewCount { get; set; }
    public List<DogSummaryResponse> Dogs { get; set; } = [];
}

public sealed class OwnerSummaryResponse
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Bio { get; set; }
    public string? ProfilePhotoUrl { get; set; }
    public string Slug { get; set; } = string.Empty;
    public decimal AggregateRating { get; set; }
    public int ReviewCount { get; set; }
}