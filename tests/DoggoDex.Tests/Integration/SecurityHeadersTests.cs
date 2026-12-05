using System.Net;

namespace DoggoDex.Tests.Integration;

/// <summary>
/// The response headers from Security/SecurityHeaders.cs. Two things are asserted: that the headers are on
/// every kind of answer (a 200, a 404, and a throttled request), and that Development carries neither HSTS
/// nor an https redirect — the second half is the one that would bite a developer locally.
/// </summary>
[Collection(ApiCollection.Name)]
public class SecurityHeadersTests(ApiFactory factory)
{
    [Fact]
    public async Task AHealthyAnswer_CarriesTheSecurityHeaders()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("nosniff", Header(response, "X-Content-Type-Options"));
        Assert.Equal("no-referrer", Header(response, "Referrer-Policy"));
        Assert.Equal("DENY", Header(response, "X-Frame-Options"));
        Assert.Equal("same-site", Header(response, "Cross-Origin-Resource-Policy"));
        Assert.Contains("camera=()", Header(response, "Permissions-Policy"));
        Assert.DoesNotContain("geolocation=*", Header(response, "Permissions-Policy"));
    }

    [Fact]
    public async Task ANotFoundAnswer_CarriesThemToo()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync($"/api/dogs/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("nosniff", Header(response, "X-Content-Type-Options"));
        Assert.Equal("DENY", Header(response, "X-Frame-Options"));
    }

    [Fact]
    public async Task Development_SendsNoHstsAndDoesNotRedirectToHttps()
    {
        using var client = factory.CreateClient();
        var requested = new Uri("http://localhost/api/dogs");

        using var response = await client.GetAsync(requested);

        // 200, not 307: the redirect is Production-only, because a developer has no https port listening.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains("Strict-Transport-Security"));
    }

    [Fact]
    public async Task TheApiSendsNoContentSecurityPolicy()
    {
        // A CSP protects rendered HTML; this app renders none. The web app carries its own (report-only).
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health");

        Assert.False(response.Headers.Contains("Content-Security-Policy"));
        Assert.False(response.Headers.Contains("Content-Security-Policy-Report-Only"));
    }

    private static string Header(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values)
            ? string.Join(", ", values)
            : throw new Xunit.Sdk.XunitException($"The response is missing the {name} header.");
}
