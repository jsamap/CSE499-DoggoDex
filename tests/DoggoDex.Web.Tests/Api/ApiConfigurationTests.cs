using DoggoDex.Web.Api;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace DoggoDex.Web.Tests.Api;

/// <summary>
/// <c>Api:AccessToken</c> exists so the real API can be exercised before the sign-in flow (DOG-11) lands.
/// It is a real person's claims in configuration, so these tests pin the rule that makes it safe: honoured
/// in Development, refused everywhere else — at startup, not at the first request.
/// </summary>
public class ApiConfigurationTests
{
    private const string Token = "eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxIn0.signature";

    [Fact]
    public void ResolveAccessToken_ReturnsTheConfiguredTokenInDevelopment()
    {
        var token = ApiConfiguration.ResolveAccessToken(Config(Token), Environment("Development"));

        Assert.Equal(Token, token);
    }

    [Theory]
    [InlineData("Staging")]
    [InlineData("Production")]
    public void ResolveAccessToken_ThrowsOutsideDevelopment(string environmentName)
    {
        var exception = Assert.Throws<InvalidOperationException>(
            () => ApiConfiguration.ResolveAccessToken(Config(Token), Environment(environmentName)));

        Assert.Contains("Api:AccessToken", exception.Message);
        Assert.Contains(environmentName, exception.Message);
        Assert.Contains("DOG-11", exception.Message);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Staging")]
    [InlineData("Production")]
    public void ResolveAccessToken_IsNullWhenTheKeyIsAbsent(string environmentName)
    {
        Assert.Null(ApiConfiguration.ResolveAccessToken(Config(null), Environment(environmentName)));
    }

    [Theory]
    [InlineData("Development", Token)]
    [InlineData("Staging", null)]
    [InlineData("Production", null)]
    public void ConfiguredApiTokenStore_OnlyHandsOutTheTokenInDevelopment(
        string environmentName,
        string? expected)
    {
        var store = new ConfiguredApiTokenStore(Config(Token), Environment(environmentName));

        Assert.Equal(expected, store.Token);
    }

    [Theory]
    [InlineData("Staging")]
    [InlineData("Production")]
    public void AddDoggoDexApi_FailsAtStartupWhenTheDevelopmentTokenIsSetOutsideDevelopment(
        string environmentName)
    {
        var services = new ServiceCollection();

        // Registration is what Program.cs does before builder.Build(), so an exception here is a host that
        // refuses to start: exactly the behaviour staging and production need.
        var exception = Assert.Throws<InvalidOperationException>(
            () => services.AddDoggoDexApi(Config(Token), Environment(environmentName)));

        Assert.Contains("Api:AccessToken", exception.Message);
    }

    [Fact]
    public void AddDoggoDexApi_StartsWithTheTokenInDevelopment()
    {
        var services = new ServiceCollection();

        services.AddDoggoDexApi(Config(Token), Environment("Development"));

        using var provider = services.BuildServiceProvider();
        var store = provider.GetRequiredService<IApiTokenStore>();

        Assert.Equal(Token, store.Token);
    }

    [Fact]
    public void AddDoggoDexApi_StartsWithoutATokenOutsideDevelopment()
    {
        var services = new ServiceCollection();

        services.AddDoggoDexApi(Config(null), Environment("Production"));

        using var provider = services.BuildServiceProvider();

        Assert.Null(provider.GetRequiredService<IApiTokenStore>().Token);
    }

    private static IConfiguration Config(string? accessToken) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ApiBaseUrl"] = "https://api.example.test/",
                [ApiConfiguration.AccessTokenKey] = accessToken
            })
            .Build();

    private static IHostEnvironment Environment(string name) => new TestHostEnvironment(name);

    private sealed class TestHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;

        public string ApplicationName { get; set; } = "DoggoDex.Web";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
