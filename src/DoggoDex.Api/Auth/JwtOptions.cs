namespace DoggoDex.Api.Auth;

public class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Key { get; set; } = "";
    public string Issuer { get; set; } = "doggodex-api";
    public string Audience { get; set; } = "doggodex-web";
    /// <summary>
    /// How long an access token lives. Fifteen minutes by default (DOG-9): short enough that a stolen token is
    /// worth little, long enough that the web app is not refreshing on every request.
    /// </summary>
    public int ExpiryMinutes { get; set; } = 15;

    /// <summary>
    /// How long a refresh token — and therefore a session — lives. Seven days by default: a week of not using the
    /// site is what signs somebody out, rather than the length of an access token.
    /// </summary>
    public int RefreshDays { get; set; } = 7;
}