using System.Net;
using System.Net.Http.Json;
using DoggoDex.Shared.Profiles;

namespace DoggoDex.Web.Api;

/// <summary>
/// Real client for the dog endpoints (<c>DogsController</c>): <c>GET api/dogs/{id}</c>,
/// <c>POST api/dogs</c>, <c>PUT api/dogs/{id}</c> and <c>DELETE api/dogs/{id}</c>.
/// </summary>
/// <remarks>
/// A 401 becomes <see cref="SignInRequiredException"/>, exactly like <see cref="HttpOwnerApi"/> and
/// <see cref="HttpProfileApi"/>; a 403 (someone else's dog, or an account that is not an Owner) stays an
/// <see cref="AccountOutcomeStatus.Forbidden"/> because signing in again would not change it.
/// </remarks>
public sealed class HttpDogApi(HttpClient http) : IDogApi
{
    public async Task<AccountOutcome<DogResponse>> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        using var response = await http.GetAsync($"api/dogs/{id}", cancellationToken).ConfigureAwait(false);

        return await ReadAsync(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task<AccountOutcome<DogResponse>> CreateAsync(
        DogUpsertRequest request,
        CancellationToken cancellationToken = default)
    {
        using var response = await http
            .PostAsJsonAsync("api/dogs", request, cancellationToken)
            .ConfigureAwait(false);

        return await ReadAsync(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task<AccountOutcome<DogResponse>> UpdateAsync(
        Guid id,
        DogUpsertRequest request,
        CancellationToken cancellationToken = default)
    {
        using var response = await http
            .PutAsJsonAsync($"api/dogs/{id}", request, cancellationToken)
            .ConfigureAwait(false);

        return await ReadAsync(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task<AccountOutcome<DogResponse>> RemoveAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        using var response = await http.DeleteAsync($"api/dogs/{id}", cancellationToken).ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new SignInRequiredException($"DELETE api/dogs/{id} needs a signed-in user.");
        }

        // 204 carries no body, which is why this does not go through ReadAsync.
        if (!response.IsSuccessStatusCode)
        {
            return await ApiProblem.FailureAsync<DogResponse>(response, cancellationToken).ConfigureAwait(false);
        }

        return new AccountOutcome<DogResponse>(AccountOutcomeStatus.Removed);
    }

    private static async Task<AccountOutcome<DogResponse>> ReadAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new SignInRequiredException(
                $"{response.RequestMessage?.RequestUri?.AbsolutePath ?? "api/dogs"} needs a signed-in user.");
        }

        if (!response.IsSuccessStatusCode)
        {
            return await ApiProblem.FailureAsync<DogResponse>(response, cancellationToken).ConfigureAwait(false);
        }

        var dog = await response.Content
            .ReadFromJsonAsync<DogResponse>(cancellationToken)
            .ConfigureAwait(false);

        return dog is null
            ? new AccountOutcome<DogResponse>(
                AccountOutcomeStatus.Unavailable,
                Message: "The profile service returned an empty body.")
            : new AccountOutcome<DogResponse>(AccountOutcomeStatus.Saved, dog);
    }
}
