using System.Net.Http.Headers;

namespace DoggoDex.Web.Api;

/// <summary>
/// The bearer token every API call should carry, or null while nobody is signed in. One abstraction so
/// there is one answer to "how does a request get a token?": the implementation reads the signed-in user's
/// cookie and falls back to the development stand-in (<see cref="HttpContextApiTokenStore"/>).
/// </summary>
public interface IApiTokenStore
{
    string? Token { get; }
}

/// <summary>
/// Attaches <see cref="IApiTokenStore.Token"/> to every outgoing request that has no Authorization header
/// yet. A client that sets its own header keeps it, so a per-call token can never be overwritten here;
/// everything else (profiles, search, reviews, the account pages' own writes) gets the current user's token
/// from here.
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


