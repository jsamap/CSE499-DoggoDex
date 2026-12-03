using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace DoggoDex.Tests.Integration;

/// <summary>
/// The parts of the pipeline that only exist outside Development, asserted in <c>Staging</c> because that is
/// the environment <c>render.yaml</c> gives both services. Two of these would fail a Render deploy rather
/// than a page: the platform's health checker probes the container over plain HTTP, and Swagger must not be
/// served. The redirect is tested by setting <c>HTTPS_PORT</c>, which is the only way to make the redirection
/// middleware act inside a test host — without a port it logs a warning and passes the request through.
/// </summary>
[Collection(ApiCollection.Name)]
public class StagingPipelineTests(ApiFactory factory)
{
    private const string HttpsPort = "443";

    [Fact]
    public async Task TheHealthCheck_AnswersPlainHttp_SoAPlatformProbeIsNotRedirected()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        using var staging = StagingFactory();
        using var client = staging.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        using var response = await client.GetAsync(new Uri("http://localhost/health"));

        // 200, not 307: the checker does not send X-Forwarded-Proto, and following a redirect to a port
        // nothing listens on would mark the deploy unhealthy.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains("Location"));
    }

    [Fact]
    public async Task EverythingElse_IsStillRedirectedToHttps()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        using var staging = StagingFactory();
        using var client = staging.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        using var response = await client.GetAsync(new Uri("http://localhost/api/dogs"));

        Assert.Equal(HttpStatusCode.TemporaryRedirect, response.StatusCode);
        Assert.Equal("https", response.Headers.Location?.Scheme);
    }

    [Fact]
    public async Task Swagger_IsNotServedOutsideDevelopment()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        using var staging = StagingFactory();
        using var client = staging.CreateClient();

        using var document = await client.GetAsync($"/swagger/v1/swagger.json");
        using var ui = await client.GetAsync("/swagger/index.html");

        Assert.Equal(HttpStatusCode.NotFound, document.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, ui.StatusCode);
    }

    /// <summary>
    /// A second host over the same database, in Staging with a known https port so the redirect can fire.
    /// </summary>
    private WebApplicationFactory<Program> StagingFactory() =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Staging");
            builder.UseSetting("HTTPS_PORT", HttpsPort);
        });
}
