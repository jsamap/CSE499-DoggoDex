namespace DoggoDex.Web.Api;

/// <summary>
/// THE place the web app resolves <c>ApiBaseUrl</c> and <c>Api:UseMocks</c>, so every client —
/// <see cref="IProfileApi"/>, <see cref="IReviewApi"/> and main's <c>DoggoDexApiClient</c> — cannot
/// drift apart into two base addresses or two "are we mocking?" answers.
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
    /// Mocks are a development tool. The fallback is false so a deployment that forgets or misspells the
    /// key talks to the real API instead of quietly rendering seeded profiles.
    /// </summary>
    public static bool UseMocks(IConfiguration configuration) =>
        configuration.GetValue("Api:UseMocks", false);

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
