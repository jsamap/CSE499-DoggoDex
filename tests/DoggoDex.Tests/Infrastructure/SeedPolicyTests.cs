using DoggoDex.Api.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace DoggoDex.Tests.Infrastructure;

/// <summary>
/// The rules that keep the demo dataset — and the Admin account with the published password — out of
/// staging and production. These are the cheapest possible tests of the rule and the ones that must never
/// start failing.
/// </summary>
public class SeedPolicyTests
{
    [Theory]
    [InlineData("Staging")]
    [InlineData("Production")]
    public void Seeding_IsOffByDefaultOutsideDevelopment(string environmentName)
    {
        Assert.False(SeedPolicy.IsSeedingEnabled(Config(null), Environment(environmentName)));
    }

    [Theory]
    [InlineData("Staging")]
    [InlineData("Production")]
    public void Seeding_IsOffWhenTheKeyIsPresentButFalse(string environmentName)
    {
        Assert.False(SeedPolicy.IsSeedingEnabled(Config(false), Environment(environmentName)));
    }

    [Fact]
    public void Seeding_IsOnInDevelopmentWithoutAnyConfiguration()
    {
        Assert.True(SeedPolicy.IsSeedingEnabled(Config(null), Environment("Development")));
    }

    [Theory]
    [InlineData("Staging")]
    [InlineData("Production")]
    public void Seeding_IsOnOutsideDevelopmentOnlyWhenExplicitlyEnabled(string environmentName)
    {
        Assert.True(SeedPolicy.IsSeedingEnabled(Config(true), Environment(environmentName)));
    }

    [Theory]
    [InlineData("Staging")]
    [InlineData("Production")]
    public void DemoAccounts_AreNeverAllowedOutsideDevelopmentEvenWhenSeedingIsEnabled(string environmentName)
    {
        var environment = Environment(environmentName);

        Assert.True(SeedPolicy.IsSeedingEnabled(Config(true), environment));
        Assert.False(SeedPolicy.AllowsDemoAccounts(environment));
    }

    [Fact]
    public void DemoAccounts_AreAllowedInDevelopment()
    {
        Assert.True(SeedPolicy.AllowsDemoAccounts(Environment("Development")));
    }

    private static IConfiguration Config(bool? seedEnabled) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [SeedPolicy.EnabledKey] = seedEnabled?.ToString()
            })
            .Build();

    private static IHostEnvironment Environment(string name) => new TestHostEnvironment(name);

    private sealed class TestHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;

        public string ApplicationName { get; set; } = "DoggoDex.Api";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
