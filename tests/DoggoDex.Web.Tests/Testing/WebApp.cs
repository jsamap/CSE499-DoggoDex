using System.Text.RegularExpressions;
using DoggoDex.Web.Api;
using DoggoDex.Shared.Profiles;
using DoggoDex.Shared.Search;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace DoggoDex.Web.Tests.Testing;

/// <summary>
/// The web app, started in-process, so a test can speak HTTP to it and read the cookie a browser would get.
/// </summary>
/// <remarks>
/// <para>
/// Development on purpose: that is the only environment where the API clients can be registered without a real
/// API (mocks) and where a configured <c>Api:AccessToken</c> is allowed, so a test starts the app it is
/// testing rather than a differently configured one.
/// </para>
/// <para>
/// Tests replace the API clients through <paramref name="configureServices"/> instead of pointing
/// <c>ApiBaseUrl</c> at a stub server: what is under test here is the web app's own behaviour (the cookie it
/// writes, the redirect it makes), not HTTP plumbing.
/// </para>
/// </remarks>
internal sealed class WebApp : WebApplicationFactory<Program>
{
    private readonly Action<IServiceCollection>? _configureServices;
    private readonly string _environment;

    /// <param name="configureServices">Replaces API clients (and anything else) for the test.</param>
    /// <param name="environment">
    /// Development by default, because that is where the mocks and a configured <c>Api:AccessToken</c> are
    /// allowed. A test that cares about a pipeline middleware registered *only* outside Development — the
    /// exception handler, HSTS — has to ask for <c>Staging</c>, or it tests a pipeline a deployment never runs.
    /// </param>
    public WebApp(Action<IServiceCollection>? configureServices = null, string environment = "Development")
    {
        _configureServices = configureServices;
        _environment = environment;
    }

    /// <summary>A client that keeps cookies and does not follow redirects, i.e. what a browser does for a form post.</summary>
    public HttpClient CreateBrowser() => CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false,
        HandleCookies = true
    });

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_environment);

        if (!string.Equals(_environment, "Development", StringComparison.Ordinal))
        {
            // The app refuses to start outside Development without a base address (Api/ApiConfiguration), and
            // every client is replaced by a stub below, so this address is never called.
            builder.UseSetting("ApiBaseUrl", "http://127.0.0.1:9/");
        }

        builder.ConfigureTestServices(services => _configureServices?.Invoke(services));
    }
}

/// <summary>The hidden antiforgery field a statically rendered form posts back.</summary>
internal static class AntiforgeryField
{
    public const string Name = "__RequestVerificationToken";

    /// <summary>
    /// Pulls the token out of rendered HTML. Both attribute orders are accepted, because the framework decides
    /// it — and a test that fails on attribute order is a test about HTML serialisation, not about auth.
    /// </summary>
    public static string From(string html)
    {
        var nameFirst = Regex.Match(
            html,
            $"name=\"{Name}\"[^>]*?value=\"(?<token>[^\"]+)\"");

        if (nameFirst.Success)
        {
            return nameFirst.Groups["token"].Value;
        }

        var valueFirst = Regex.Match(
            html,
            $"value=\"(?<token>[^\"]+)\"[^>]*?name=\"{Name}\"");

        if (valueFirst.Success)
        {
            return valueFirst.Groups["token"].Value;
        }

        throw new InvalidOperationException(
            $"The page carries no {Name} field. Rendered HTML:{Environment.NewLine}{html}");
    }

    /// <summary>The form handler name the framework put in the page for <paramref name="formName"/>.</summary>
    public static string HandlerFrom(string html, string formName)
    {
        // A page can carry more than one form (the dog form and its remove confirmation), each with its own
        // hidden _handler, so the one that names the form under test is the one that gets posted back.
        foreach (Match match in Regex.Matches(html, "name=\"_handler\"[^>]*?value=\"(?<handler>[^\"]+)\""))
        {
            var handler = match.Groups["handler"].Value;

            if (handler.Contains(formName, StringComparison.Ordinal))
            {
                return handler;
            }
        }

        return formName;
    }
}

/// <summary>
/// A profile API that answers like the real one does for a caller whose token is missing or no longer
/// accepted: <c>401</c>, which the client turns into <see cref="SignInRequiredException"/>.
/// </summary>
internal sealed class UnauthorizedProfileApi : IProfileApi
{
    public Task<SearchResponse> SearchAsync(
        string? q,
        ProfileTypeFilter type = ProfileTypeFilter.All,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        throw new SignInRequiredException("GET api/search needs a signed-in user.");

    public Task<ProfileLookupResponse?> GetProfileAsync(string slug, CancellationToken cancellationToken = default) =>
        throw new SignInRequiredException($"GET api/profiles/{slug} needs a signed-in user.");
}

/// <summary>
/// An authentication scheme that hands the app a signed-in user without a real cookie. Used only to reach the
/// "the cookie still exists but the API rejects its token" path, where the middleware has to sign the visitor
/// out; the real cookie's own encryption is covered by the endpoint tests, which go through the actual handler.
/// </summary>
internal sealed class StaleSignInHandler(
    Microsoft.Extensions.Options.IOptionsMonitor<AuthenticationSchemeOptions> options,
    Microsoft.Extensions.Logging.ILoggerFactory logger,
    System.Text.Encodings.Web.UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "StaleCookie";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var identity = new System.Security.Claims.ClaimsIdentity(
            [new System.Security.Claims.Claim("email", "expired@example.test")],
            authenticationType: SchemeName);

        return Task.FromResult(AuthenticateResult.Success(
            new AuthenticationTicket(new System.Security.Claims.ClaimsPrincipal(identity), SchemeName)));
    }
}
