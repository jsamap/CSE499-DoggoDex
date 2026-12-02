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
            using var payload = JsonDocument.Parse(Encoding.UTF8.GetString(Base64UrlDecode(parts[1])));

            return payload.RootElement.TryGetProperty("sub", out var sub)
                && Guid.TryParse(sub.GetString(), out var id)
                    ? id
                    : null;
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
