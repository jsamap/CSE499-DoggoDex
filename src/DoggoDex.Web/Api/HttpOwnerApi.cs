using System.Net;
using System.Net.Http.Json;
using DoggoDex.Shared.Profiles;

namespace DoggoDex.Web.Api;

/// <summary>
/// Real client for the owner endpoints (<c>OwnersController</c>): <c>GET api/owners/me</c>,
/// <c>POST api/owners</c> and <c>PUT api/owners/me</c>.
/// </summary>
/// <remarks>
/// A 401 becomes <see cref="SignInRequiredException"/> so the page ends at /login (Auth/SignInRedirectMiddleware)
/// instead of rendering a dead form; every other failure is an <see cref="AccountOutcome{T}"/> the page can show.
/// </remarks>
public sealed class HttpOwnerApi(HttpClient http) : IOwnerApi
{
    private const string MinePath = "api/owners/me";

    public async Task<AccountOutcome<OwnerResponse>> GetMineAsync(CancellationToken cancellationToken = default)
    {
        using var response = await http.GetAsync(MinePath, cancellationToken).ConfigureAwait(false);

        return await ReadAsync(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task<AccountOutcome<OwnerResponse>> CreateAsync(
        OwnerUpsertRequest request,
        CancellationToken cancellationToken = default)
    {
        using var response = await http
            .PostAsJsonAsync("api/owners", request, cancellationToken)
            .ConfigureAwait(false);

        return await ReadAsync(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task<AccountOutcome<OwnerResponse>> UpdateAsync(
        OwnerUpsertRequest request,
        CancellationToken cancellationToken = default)
    {
        using var response = await http
            .PutAsJsonAsync(MinePath, request, cancellationToken)
            .ConfigureAwait(false);

        return await ReadAsync(response, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<AccountOutcome<OwnerResponse>> ReadAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new SignInRequiredException($"{response.RequestMessage?.RequestUri?.AbsolutePath ?? MinePath} needs a signed-in user.");
        }

        if (!response.IsSuccessStatusCode)
        {
            return await ApiProblem.FailureAsync<OwnerResponse>(response, cancellationToken).ConfigureAwait(false);
        }

        var owner = await response.Content
            .ReadFromJsonAsync<OwnerResponse>(cancellationToken)
            .ConfigureAwait(false);

        return owner is null
            ? new AccountOutcome<OwnerResponse>(
                AccountOutcomeStatus.Unavailable,
                Message: "The profile service returned an empty body.")
            : new AccountOutcome<OwnerResponse>(AccountOutcomeStatus.Saved, owner);
    }
}
