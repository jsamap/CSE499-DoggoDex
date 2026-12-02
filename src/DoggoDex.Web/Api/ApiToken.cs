using System.Text;
using System.Text.Json;

namespace DoggoDex.Web.Api;

/// <summary>
/// Reads the <c>sub</c> claim out of the configured JWT so the UI can recognise the signature it already has
/// (the API uses the same claim — see <c>DoggoDex.Api.Auth.TokenService</c>). Deliberately does not validate
/// the token: the API does that on every request, and the value only drives display decisions here.
/// </summary>
public static class ApiToken
{
    /// <summary>The <c>sub</c> claim as a <see cref="Guid"/>, or null when there is no usable token.</summary>
    public static Guid? Subject(string? token)
    {
        using var payload = Payload(token);

        if (payload is null
            || !payload.RootElement.TryGetProperty("sub", out var sub)
            || sub.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        return Guid.TryParse(sub.GetString(), out var id) ? id : null;
    }

    /// <summary>
    /// The token's own <c>exp</c> (seconds since the Unix epoch) as a UTC instant, or null when the token is
    /// unreadable or carries no expiry. The sign-in cookie expires exactly here, so the browser and the API
    /// agree on when the session is over: <c>AuthResponse.ExpiresAtUtc</c> was rounded to seconds by the JWT
    /// writer, and reading <c>exp</c> avoids ever expiring the cookie a fraction late.
    /// </summary>
    public static DateTimeOffset? ExpiresAtUtc(string? token)
    {
        using var payload = Payload(token);

        if (payload is null || !payload.RootElement.TryGetProperty("exp", out var exp))
        {
            return null;
        }

        long? seconds = exp.ValueKind switch
        {
            JsonValueKind.Number when exp.TryGetInt64(out var number) => number,
            JsonValueKind.String when long.TryParse(exp.GetString(), out var number) => number,
            _ => null
        };

        return seconds is { } value ? FromUnixSeconds(value) : null;
    }

    private static DateTimeOffset? FromUnixSeconds(long seconds) =>
        seconds is > 0 and < 253402300799
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;

    /// <summary>
    /// The token's payload, parsed but not validated — the API validates the signature on every request, and
    /// these values only drive display and cookie-lifetime decisions here. Any malformed part of the token is a
    /// null answer, never an exception.
    /// </summary>
    private static JsonDocument? Payload(string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var parts = token.Split('.');

        if (parts.Length < 2)
        {
            return null;
        }

        try
        {
            return JsonDocument.Parse(Encoding.UTF8.GetString(Base64UrlDecode(parts[1])));
        }
        catch (Exception exception) when (exception is FormatException or JsonException)
        {
            return null;
        }
    }

    private static byte[] Base64UrlDecode(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');

        padded += (padded.Length % 4) switch
        {
            2 => "==",
            3 => "=",
            _ => ""
        };

        return Convert.FromBase64String(padded);
    }
}
