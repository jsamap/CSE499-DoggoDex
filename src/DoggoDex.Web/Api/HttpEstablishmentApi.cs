using System.Net;
using System.Net.Http.Json;
using DoggoDex.Shared.Establishments;

namespace DoggoDex.Web.Api;

/// <summary>
/// Real client for the establishment endpoints (<c>EstablishmentsController</c>):
/// <c>GET api/establishments/{id}</c>, <c>GET api/establishments/me</c>, <c>POST api/establishments</c> and
/// <c>PUT api/establishments/me</c>.
/// </summary>
/// <remarks>
/// A 401 becomes <see cref="SignInRequiredException"/> so the page ends at /login (Auth/SignInRedirectMiddleware)
/// instead of rendering a dead form; everything else is an <see cref="AccountOutcome{T}"/> the page can show.
/// </remarks>
public sealed class HttpEstablishmentApi(HttpClient http) : IEstablishmentApi
{
    private const string MinePath = "api/establishments/me";

    public async Task<AccountOutcome<EstablishmentResponse>> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        using var response = await http.GetAsync($"api/establishments/{id}", cancellationToken).ConfigureAwait(false);

        return await ReadAsync(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task<AccountOutcome<EstablishmentResponse>> GetMineAsync(
        CancellationToken cancellationToken = default)
    {
        using var response = await http.GetAsync(MinePath, cancellationToken).ConfigureAwait(false);

        return await ReadAsync(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task<AccountOutcome<EstablishmentResponse>> CreateAsync(
        EstablishmentUpsertRequest request,
        CancellationToken cancellationToken = default)
    {
        using var response = await http
            .PostAsJsonAsync("api/establishments", request, cancellationToken)
            .ConfigureAwait(false);

        return await ReadAsync(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task<AccountOutcome<EstablishmentResponse>> UpdateAsync(
        EstablishmentUpsertRequest request,
        CancellationToken cancellationToken = default)
    {
        using var response = await http
            .PutAsJsonAsync(MinePath, request, cancellationToken)
            .ConfigureAwait(false);

        return await ReadAsync(response, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<AccountOutcome<EstablishmentResponse>> ReadAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new SignInRequiredException(
                $"{response.RequestMessage?.RequestUri?.AbsolutePath ?? "api/establishments"} needs a signed-in user.");
        }

        if (!response.IsSuccessStatusCode)
        {
            return await ApiProblem.FailureAsync<EstablishmentResponse>(response, cancellationToken)
                .ConfigureAwait(false);
        }

        var establishment = await response.Content
            .ReadFromJsonAsync<EstablishmentResponse>(cancellationToken)
            .ConfigureAwait(false);

        return establishment is null
            ? new AccountOutcome<EstablishmentResponse>(
                AccountOutcomeStatus.Unavailable,
                Message: "The profile service returned an empty body.")
            : new AccountOutcome<EstablishmentResponse>(AccountOutcomeStatus.Saved, establishment);
    }
}
