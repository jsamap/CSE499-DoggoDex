using System.Text;
using System.Text.Json;

namespace DoggoDex.Web.Tests.Testing;

/// <summary>
/// Builds a JWT-shaped string with the payload the web app reads. The signature is deliberately junk: nothing
/// in the web app validates it (the API does, on every request), so a real signing key here would only hide
/// the fact that these tests are about reading claims and expiry, not about trust.
/// </summary>
internal static class TestJwt
{
    /// <summary>A token whose <c>exp</c> is exactly <paramref name="expiresAtUtc"/>, rounded down to seconds.</summary>
    public static string WithExpiry(DateTimeOffset expiresAtUtc, Guid? subject = null, string? role = null, string? email = null)
    {
        var payload = new Dictionary<string, object>
        {
            ["exp"] = expiresAtUtc.ToUnixTimeSeconds()
        };

        if (subject is { } id)
        {
            payload["sub"] = id.ToString();
        }

        if (role is not null)
        {
            payload["role"] = role;
        }

        if (email is not null)
        {
            payload["email"] = email;
        }

        return $"{Encode("""{"alg":"HS256","typ":"JWT"}""")}.{Encode(JsonSerializer.Serialize(payload))}.signature";
    }

    /// <summary>A token with no <c>exp</c> at all, for the "the API forgot to send an expiry" path.</summary>
    public static string WithoutExpiry(Guid? subject = null) =>
        $"{Encode("""{"alg":"HS256","typ":"JWT"}""")}." +
        $"{Encode(JsonSerializer.Serialize(new Dictionary<string, string> { ["sub"] = subject?.ToString() ?? Guid.NewGuid().ToString() }))}" +
        ".signature";

    /// <summary>Not a token at all: two dots, payload that will not parse as JSON.</summary>
    public const string Malformed = "header.not-base64-json.signature";

    private static string Encode(string json) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(json))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
}
