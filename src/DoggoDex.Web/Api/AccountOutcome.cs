using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;

namespace DoggoDex.Web.Api;

/// <summary>
/// How one owner/dog call ended, in terms a page can render. The account pages read and write the same two
/// resources, and every answer the API gives them — a profile, a validation problem, "you already have one",
/// "that is not your dog" — has to become one of these instead of an exception or a status code in a component.
/// </summary>
public enum AccountOutcomeStatus
{
    /// <summary>200/201 — the profile (owner or dog) is in <see cref="AccountOutcome{T}.Value"/>.</summary>
    Saved,

    /// <summary>204 — the profile was deleted.</summary>
    Removed,

    /// <summary>400 — the API's own rules rejected the details (an empty name, an age out of range).</summary>
    Invalid,

    /// <summary>409 — the account already has a profile of this kind.</summary>
    Conflict,

    /// <summary>403 — the signed-in account's role cannot do this (only an Owner can have dogs).</summary>
    Forbidden,

    /// <summary>404 — no such profile. Also the "you have not created one yet" answer for <c>GET …/me</c>.</summary>
    NotFound,

    /// <summary>5xx, an unreadable body, or no answer at all.</summary>
    Unavailable
}

/// <summary>
/// The result of one owner/dog call: a status the UI can switch on, plus whatever the API said about it —
/// the saved profile, a message, and per-field validation messages when it objected to specific fields.
/// </summary>
public sealed record AccountOutcome<T>(
    AccountOutcomeStatus Status,
    T? Value = default,
    string? Message = null,
    IReadOnlyDictionary<string, string[]>? Errors = null)
{
    public bool IsSuccess => Status is AccountOutcomeStatus.Saved or AccountOutcomeStatus.Removed;

    /// <summary>First validation message for <paramref name="field"/>, or an empty string.</summary>
    public string ErrorFor(string field) =>
        Errors?.FirstOrDefault(entry => string.Equals(entry.Key, field, StringComparison.OrdinalIgnoreCase))
            .Value is { Length: > 0 } messages
            ? messages[0]
            : "";
}

/// <summary>
/// The two answers a rejected owner/dog call can carry: a plain <c>ProblemDetails</c> (title/detail — the API's
/// rule violations, e.g. "Dog name is required.") and a <c>ValidationProblemDetails</c> (per-field errors from
/// the model binder). Read once, here, so both account clients describe a failure the same way.
/// </summary>
internal static class ApiProblem
{
    /// <summary>Reads the problem body, or nothing when the response is not one (an HTML error page, an empty 500).</summary>
    public static async Task<(string? Message, Dictionary<string, string[]>? Errors)> ReadAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        try
        {
            var problem = await response.Content
                .ReadFromJsonAsync<ValidationProblemDetails>(cancellationToken)
                .ConfigureAwait(false);

            if (problem is null)
            {
                return (null, null);
            }

            var errors = problem.Errors is { Count: > 0 } fields
                ? fields.ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.OrdinalIgnoreCase)
                : null;

            return (problem.Detail ?? problem.Title, errors);
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            return (null, null);
        }
    }

    /// <summary>
    /// Turns a non-success answer into the outcome a page renders. 401 is deliberately absent: it is not one of
    /// these outcomes, it is <see cref="SignInRequiredException"/>, which ends the page with a trip to /login.
    /// </summary>
    public static async Task<AccountOutcome<T>> FailureAsync<T>(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var (message, errors) = await ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return response.StatusCode switch
        {
            HttpStatusCode.BadRequest => new AccountOutcome<T>(
                AccountOutcomeStatus.Invalid,
                Message: message ?? "Some of the details need attention.",
                Errors: errors),

            HttpStatusCode.Conflict => new AccountOutcome<T>(
                AccountOutcomeStatus.Conflict,
                Message: message ?? "That profile already exists."),

            HttpStatusCode.Forbidden => new AccountOutcome<T>(
                AccountOutcomeStatus.Forbidden,
                Message: message ?? "This account cannot do that."),

            HttpStatusCode.NotFound => new AccountOutcome<T>(
                AccountOutcomeStatus.NotFound,
                Message: message ?? "That profile no longer exists."),

            _ => new AccountOutcome<T>(
                AccountOutcomeStatus.Unavailable,
                Message: message ?? $"The profile service answered {(int)response.StatusCode}.")
        };
    }
}
