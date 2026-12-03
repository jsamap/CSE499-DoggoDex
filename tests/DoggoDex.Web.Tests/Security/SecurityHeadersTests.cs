using System.Net;
using DoggoDex.Web.Tests.Testing;

namespace DoggoDex.Web.Tests.Security;

/// <summary>
/// The response headers from Security/SecurityHeaders.cs, read over HTTP. The CSP assertions are deliberately
/// about it staying <b>report-only</b>: an enforced policy that blocks one of Blazor's scripts turns a working
/// page into a blank one, so the test that matters is "the browser is told, not stopped".
/// </summary>
public class SecurityHeadersTests
{
    [Fact]
    public async Task EveryPage_CarriesTheBaselineHeaders()
    {
        using var app = new WebApp();
        using var browser = app.CreateBrowser();

        var response = await browser.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("nosniff", Header(response, "X-Content-Type-Options"));
        Assert.Equal("strict-origin-when-cross-origin", Header(response, "Referrer-Policy"));
        Assert.Equal("DENY", Header(response, "X-Frame-Options"));
        Assert.Contains("camera=()", Header(response, "Permissions-Policy"));
    }

    [Fact]
    public async Task ThePolicy_IsReportOnlyAndNeverEnforced()
    {
        using var app = new WebApp();
        using var browser = app.CreateBrowser();

        var response = await browser.GetAsync("/search");

        var headerNames = HeadersOf(response);

        Assert.Contains("Content-Security-Policy-Report-Only", headerNames);

        // The one enforcing CSP on the wire is Blazor's own narrow "frame-ancestors 'self'" (added for
        // enhanced navigation in .NET 10). Ours must never appear in an enforcing header: the assertion is
        // that an enforced policy carries none of the directives this app depends on.
        var enforced = headerNames.Contains("Content-Security-Policy")
            ? Header(response, "Content-Security-Policy")
            : "";

        Assert.DoesNotContain("default-src", enforced, StringComparison.Ordinal);
        Assert.DoesNotContain("script-src", enforced, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ThePolicy_AllowsBlazorAndGoogleFonts_AndTheApiOrigin()
    {
        using var app = new WebApp();
        using var browser = app.CreateBrowser();

        var policy = Header(await browser.GetAsync("/"), "Content-Security-Policy-Report-Only");

        Assert.Contains("default-src 'self'", policy, StringComparison.Ordinal);
        Assert.Contains("script-src 'self'", policy, StringComparison.Ordinal);
        Assert.Contains("https://fonts.googleapis.com", policy, StringComparison.Ordinal);
        Assert.Contains("https://fonts.gstatic.com", policy, StringComparison.Ordinal);
        // Development with mocks still resolves the dev-port fallback (Api/ApiConfiguration.cs).
        Assert.Contains("http://localhost:5020", policy, StringComparison.Ordinal);
        Assert.Contains("data:", policy, StringComparison.Ordinal);
        Assert.Contains("frame-ancestors 'none'", policy, StringComparison.Ordinal);
        Assert.DoesNotContain("unsafe-eval", policy, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ANotFoundPage_CarriesTheHeadersToo()
    {
        using var app = new WebApp();
        using var browser = app.CreateBrowser();

        var response = await browser.GetAsync($"/p/nobody-here-{Guid.NewGuid():N}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("nosniff", Header(response, "X-Content-Type-Options"));
        Assert.DoesNotContain("Strict-Transport-Security", HeadersOf(response));
    }

    private static string Header(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values)
            ? string.Join(", ", values)
            : throw new Xunit.Sdk.XunitException($"The response is missing the {name} header.");

    /// <summary>The header names actually on the wire, case-insensitive and with no known-header aliasing.</summary>
    private static List<string> HeadersOf(HttpResponseMessage response) =>
        response.Headers.Select(header => header.Key).ToList();
}
