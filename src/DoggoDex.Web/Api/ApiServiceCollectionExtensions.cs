namespace DoggoDex.Web.Api;

/// <summary>
/// Registers both API clients behind the <c>Api:UseMocks</c> switch so pages only ever see the
/// interfaces. Extracted from <c>Program.cs</c> so every new endpoint (profiles, search, reviews)
/// shares one definition of "mocks or real" instead of growing another copy of the if/else.
/// </summary>
public static class ApiServiceCollectionExtensions
{
    /// <summary>Fallback base address when <c>Api:BaseUrl</c> is missing — the API's dev port.</summary>
    public const string DefaultBaseUrl = "http://localhost:5099/";

    public static IServiceCollection AddDoggoDexApi(this IServiceCollection services, IConfiguration configuration)
    {
        // The fallback is false: a deployment that forgets or misspells the key talks to the real API
        // instead of quietly rendering seeded mock data. Mocks are switched on by
        // appsettings.Development.json only.
        if (configuration.GetValue("Api:UseMocks", false))
        {
            services.AddSingleton<IProfileApi, MockProfileApi>();
            services.AddSingleton<IReviewApi, MockReviewApi>();

            return services;
        }

        var baseUrl = new Uri(configuration["Api:BaseUrl"] ?? DefaultBaseUrl);

        services.AddHttpClient<IProfileApi, HttpProfileApi>(client => client.BaseAddress = baseUrl);
        services.AddHttpClient<IReviewApi, HttpReviewApi>(client => client.BaseAddress = baseUrl);

        return services;
    }
}
