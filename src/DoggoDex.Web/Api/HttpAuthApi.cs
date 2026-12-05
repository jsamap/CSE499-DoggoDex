using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DoggoDex.Shared.Auth;
using Microsoft.AspNetCore.Mvc;

namespace DoggoDex.Web.Api;

/// <summary>
/// Client for <c>POST api/auth/login</c> and <c>POST api/auth/register</c>. Both endpoints are anonymous, so
/// this client is registered <b>without</b> <see cref="BearerTokenHandler"/>: signing in must not depend on,
/// or leak, whatever token the current request happens to carry.
/// </summary>
public sealed class HttpAuthApi(HttpClient http) : IAuthApi
{
    public Task<AuthOutcome> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default) =>
        PostAsync("api/auth/login", request, cancellationToken);

    public Task<AuthOutcome> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default) =>
        PostAsync("api/auth/register", request, cancellationToken);

    /// <summary>
    /// <c>POST api/auth/refresh</c>. Anonymous at the API — the refresh token in the body is the credential — so like
    /// sign-in this client carries no <see cref="BearerTokenHandler"/>.
    /// </summary>
    public async Task<AuthOutcome> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        var outcome = await PostAsync(
                "api/auth/refresh",
                new RefreshTokenRequest { RefreshToken = refreshToken },
                cancellationToken)
            .ConfigureAwait(false);

        // 401 on this endpoint does not mean "wrong password"; it means the session cannot be renewed. The message
        // the visitor sees is the difference between "try again" and "sign in again".
        return outcome.Status == AuthStatus.InvalidCredentials
            ? new AuthOutcome(AuthStatus.SessionExpired)
            : outcome;
    }

    /// <summary>
    /// <c>POST api/auth/logout</c>. Never throws: a sign-out that fails at the API must still sign this browser out,
    /// so the caller is told what happened and carries on either way.
    /// </summary>
    public async Task<bool> LogoutAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await http
                .PostAsJsonAsync(
                    "api/auth/logout",
                    new RefreshTokenRequest { RefreshToken = refreshToken },
                    cancellationToken)
                .ConfigureAwait(false);

            return response.IsSuccessStatusCode;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            return false;
        }
    }

    private async Task<AuthOutcome> PostAsync<TRequest>(
        string url,
        TRequest body,
        CancellationToken cancellationToken)
    {
        using var response = await http
            .PostAsJsonAsync(url, body, cancellationToken)
            .ConfigureAwait(false);

        switch (response.StatusCode)
        {
            case HttpStatusCode.OK:
            {
                var auth = await response.Content
                    .ReadFromJsonAsync<AuthResponse>(cancellationToken)
                    .ConfigureAwait(false);

                // A 200 with no token would sign the browser in with nothing to send, so it is treated as a
                // broken answer rather than a success.
                return auth is { Token.Length: > 0 }
                    ? new AuthOutcome(AuthStatus.SignedIn, auth)
                    : new AuthOutcome(AuthStatus.Unavailable, Message: "The sign-in service returned no token.");
            }

            case HttpStatusCode.Unauthorized:
                return new AuthOutcome(AuthStatus.InvalidCredentials);

            case HttpStatusCode.Conflict:
                return new AuthOutcome(
                    AuthStatus.EmailTaken,
                    Message: await ReadProblemTitleAsync(response, cancellationToken).ConfigureAwait(false));

            case HttpStatusCode.BadRequest:
                return await ReadValidationAsync(response, cancellationToken).ConfigureAwait(false);

            default:
                return new AuthOutcome(
                    AuthStatus.Unavailable,
                    Message: $"The sign-in service answered {(int)response.StatusCode}.");
        }
    }

    /// <summary>
    /// 400 is the API's model-state answer: <c>ValidationProblemDetails</c>, keyed by property name. Its
    /// per-field messages are passed through so the form shows the API's own wording instead of a guess.
    /// </summary>
    private static async Task<AuthOutcome> ReadValidationAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        try
        {
            var problem = await response.Content
                .ReadFromJsonAsync<ValidationProblemDetails>(cancellationToken)
                .ConfigureAwait(false);

            return new AuthOutcome(
                AuthStatus.InvalidInput,
                Message: problem?.Title,
                Errors: problem?.Errors is { Count: > 0 } errors ? errors.ToDictionary(e => e.Key, e => e.Value) : null);
        }
        catch (JsonException)
        {
            // A body that is not ProblemDetails says nothing useful about the fields; the summary line covers it.
            return new AuthOutcome(AuthStatus.InvalidInput);
        }
    }

    private static async Task<string?> ReadProblemTitleAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        try
        {
            var problem = await response.Content
                .ReadFromJsonAsync<ProblemDetails>(cancellationToken)
                .ConfigureAwait(false);

            return problem?.Title ?? problem?.Detail;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
