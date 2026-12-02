using System.Net.Http.Headers;

namespace DoggoDex.Web.Api;

/// <summary>
/// The bearer token every API call should carry, or null while nobody is signed in. One abstraction so
/// there is one answer to "how does a request get a token?" until the sign-in flow (DOG-11) exists.
/// </summary>
public interface IApiTokenStore
{
    string? Token { get; }
}

/// <summary>
/// Reads <c>Api:AccessToken</c> through <see cref="ApiConfiguration.AccessTokenOrNull"/>: a development
/// stand-in for DOG-11's login, so the real API can be exercised (profile pages and posting a review both
/// need a JWT) before a sign-in page exists. Development only — outside Development the store answers null
/// even if the key is set, and <see cref="ApiServiceCollectionExtensions.AddDoggoDexApi"/> fails startup
/// outright rather than letting a deployment act as whoever the token belongs to. The login flow replaces
/// this implementation; <see cref="BearerTokenHandler"/> stays as is.
/// </summary>
public sealed class ConfiguredApiTokenStore(IConfiguration configuration, IHostEnvironment environment)
    : IApiTokenStore
{
    public string? Token => ApiConfiguration.AccessTokenOrNull(configuration, environment);
}

/// <summary>
/// Attaches <see cref="IApiTokenStore.Token"/> to every outgoing request that has no Authorization header
/// yet. <c>DoggoDexApiClient</c> sets its own header for the per-call token main passes in, so that path is
/// left untouched; everything else (profiles, search, reviews) gets the shared token from here.
/// </summary>
public sealed class BearerTokenHandler(IApiTokenStore tokens) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        if (request.Headers.Authorization is null && tokens.Token is { } token)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return base.SendAsync(request, cancellationToken);
    }
}
