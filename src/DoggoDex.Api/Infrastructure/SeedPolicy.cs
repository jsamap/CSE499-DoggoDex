namespace DoggoDex.Api.Infrastructure;

/// <summary>
/// The rules that decide whether the API may write the demo dataset, and how much of it. They live in one
/// place because getting them wrong is a security problem, not a cosmetic one: every seeded account shares a
/// password that is printed in the source (<see cref="DbSeeder.SeedPassword"/>), and one of them is an Admin.
/// A staging or production database seeded with those rows is a published login, so both answers default to
/// "no".
/// </summary>
public static class SeedPolicy
{
    /// <summary>
    /// Opt-in for demo data outside Development. Deliberately absent from <c>appsettings.json</c> and from
    /// <c>render.yaml</c>, so the default everywhere but Development is off.
    /// </summary>
    public const string EnabledKey = "Seed:Enabled";

    /// <summary>
    /// Development always seeds — <c>dotnet run</c> gives a working UI with no API, no database setup and no
    /// login. Everywhere else seeding needs an explicit <c>Seed:Enabled=true</c>, so Production is never
    /// seeded by default and a misspelt key cannot turn it on.
    /// </summary>
    public static bool IsSeedingEnabled(IConfiguration configuration, IHostEnvironment environment) =>
        environment.IsDevelopment() || configuration.GetValue(EnabledKey, false);

    /// <summary>
    /// Whether the seeded accounts may use the published <see cref="DbSeeder.SeedPassword"/> and whether the
    /// Admin account may be created. Development only, even when <c>Seed:Enabled=true</c> elsewhere: an
    /// environment with a public URL must not hold an account whose password is in the repository, and the
    /// Admin account is the one that would be worth signing into.
    /// </summary>
    public static bool AllowsDemoAccounts(IHostEnvironment environment) => environment.IsDevelopment();
}
