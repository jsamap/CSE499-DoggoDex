namespace DoggoDex.Web.Api;

/// <summary>
/// THE place the web app resolves <c>ApiBaseUrl</c>, <c>Api:UseMocks</c> and <c>Api:AccessToken</c>, so every
/// client — <see cref="IProfileApi"/>, <see cref="IReviewApi"/>, <see cref="IOwnerApi"/>, <see cref="IDogApi"/>
/// and <see cref="IAuthApi"/> — cannot drift apart into two base addresses, two "are we mocking?" answers or two
/// ideas about whether a development token is allowed here.
/// </summary>
public static class ApiConfiguration
{
    /// <summary>
    /// The API's dev port (<c>src/DoggoDex.Api/Properties/launchSettings.json</c>), used only when
    /// Development has not set <c>ApiBaseUrl</c>.
    /// </summary>
    public const string DevelopmentBaseUrl = "http://localhost:5020/";

    /// <summary>
    /// The key this branch used before main introduced <c>ApiBaseUrl</c>. Still honoured as a fallback so
    /// an existing local override or Render variable keeps working; <c>ApiBaseUrl</c> wins when both are set.
    /// </summary>
    public const string LegacyBaseUrlKey = "Api:BaseUrl";

    /// <summary>
    /// The stand-in for the sign-in flow (DOG-11): a JWT pasted into configuration so the real API can be
    /// exercised before a login page exists. Honoured in Development only.
    /// </summary>
    public const string AccessTokenKey = "Api:AccessToken";

    /// <summary>
    /// Mocks are a development tool. The fallback is false so a deployment that forgets or misspells the
    /// key talks to the real API instead of quietly rendering seeded profiles.
    /// </summary>
    public static bool UseMocks(IConfiguration configuration) =>
        configuration.GetValue("Api:UseMocks", false);

    /// <summary>
    /// Resolves <see cref="AccessTokenKey"/> for a host that is starting up, and refuses to do so outside
    /// Development: a configured token is a real person's claims baked into an environment, so staging or
    /// production carrying one would silently act as that user. Failing here — during service
    /// registration, before the first request — makes the misconfiguration impossible to miss.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The key is set while the environment is not Development.
    /// </exception>
    public static string? ResolveAccessToken(IConfiguration configuration, IHostEnvironment environment)
    {
        var configured = Normalize(configuration[AccessTokenKey]);

        if (configured is null)
        {
            return null;
        }

        if (!environment.IsDevelopment())
        {
            throw new InvalidOperationException(
                $"{AccessTokenKey} is a development-only stand-in for the sign-in flow and must not be set " +
                $"when the environment is '{environment.EnvironmentName}'. Remove {AccessTokenKey} from this " +
                "environment's configuration; a deployment gets its token from the sign-in flow (DOG-11).");
        }

        return configured;
    }

    /// <summary>
    /// The per-request read behind <c>ConfiguredApiTokenStore</c>: outside Development the answer is always
    /// null, so even a deployment that somehow skipped <see cref="ResolveAccessToken"/> — a test host, a
    /// `--environment` override — never attaches a configured token to a request.
    /// </summary>
    public static string? AccessTokenOrNull(IConfiguration configuration, IHostEnvironment environment) =>
        environment.IsDevelopment() ? Normalize(configuration[AccessTokenKey]) : null;

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// Resolves the one base address every typed client uses. Development may rely on the dev-port
    /// fallback; anywhere else a missing <c>ApiBaseUrl</c> fails at startup rather than sending traffic to
    /// localhost.
    /// </summary>
    public static Uri ResolveBaseAddress(IConfiguration configuration, IHostEnvironment environment)
    {
        var configured = configuration["ApiBaseUrl"];

        if (string.IsNullOrWhiteSpace(configured))
        {
            configured = configuration[LegacyBaseUrlKey];
        }

        if (string.IsNullOrWhiteSpace(configured))
        {
            if (!environment.IsDevelopment())
            {
                throw new InvalidOperationException(
                    "Missing ApiBaseUrl configuration. Set ApiBaseUrl to the DoggoDex API's base URL.");
            }

            return new Uri(DevelopmentBaseUrl);
        }

        return new Uri(configured.TrimEnd('/') + "/");
    }
}
