namespace DoggoDex.Api.Auth;

/// <summary>
/// The lockout rules (DOG-9), under <c>Auth:Lockout</c> in configuration so a deployment can tighten them without
/// a code change.
/// </summary>
public class LockoutOptions
{
    public const string SectionName = "Auth:Lockout";

    /// <summary>Consecutive failures that lock an address. Five by default: cheap to mistype, expensive to guess.</summary>
    public int MaxFailures { get; set; } = 5;

    /// <summary>How long a lock lasts. Short enough that a real user waits, long enough to make guessing useless.</summary>
    public int Minutes { get; set; } = 5;

    /// <summary>
    /// How long an idle row is kept before it is deleted. The counter is only interesting while an attack is in
    /// progress; an address that has not been tried for a day starts again from zero anyway.
    /// </summary>
    public int StaleAfterHours { get; set; } = 24;
}
