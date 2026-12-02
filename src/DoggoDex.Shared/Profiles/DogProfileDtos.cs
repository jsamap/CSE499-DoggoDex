namespace DoggoDex.Shared.Profiles;

public sealed class DogUpsertRequest
{
    public string Name { get; set; } = string.Empty;
    public string? Breed { get; set; }
    public int? Age { get; set; }
    public string? ProfilePhotoUrl { get; set; }
}

public sealed class DogResponse
{
    public Guid Id { get; set; }
    public Guid OwnerId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Breed { get; set; }
    public int? Age { get; set; }
    public string? ProfilePhotoUrl { get; set; }
    public string Slug { get; set; } = string.Empty;
    public string ShareableId { get; set; } = string.Empty;
    public decimal AggregateRating { get; set; }
    public int ReviewCount { get; set; }
    public OwnerSummaryResponse Owner { get; set; } = new();
}

public sealed class DogSummaryResponse
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Breed { get; set; }
    public int? Age { get; set; }
    public string? ProfilePhotoUrl { get; set; }
    public string Slug { get; set; } = string.Empty;
    public decimal AggregateRating { get; set; }
    public int ReviewCount { get; set; }
}