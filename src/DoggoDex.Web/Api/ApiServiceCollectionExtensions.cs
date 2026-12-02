using DoggoDex.Web.Services;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DoggoDex.Web.Api;

/// <summary>
/// Registers every API client the pages talk to, so each new endpoint shares one definition of "mocks or
/// real" instead of growing another copy of the if/else. That includes main's <c>DoggoDexApiClient</c>: all
/// of them get the one base address from <see cref="ApiConfiguration.ResolveBaseAddress"/> and the one
/// bearer-token handler, <see cref="BearerTokenHandler"/>.
/// </summary>
public static class ApiServiceCollectionExtensions
{
    public static IServiceCollection AddDoggoDexApi(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        // The store is a singleton resolved from the root provider, so its accessor has to be available there:
        // registering it here means a host cannot wire up the API clients without the one dependency that makes
        // them per-request safe. AddHttpContextAccessor is idempotent.
        services.AddHttpContextAccessor();

        // Built from the configuration and environment this method was given, so the store answers from exactly
        // the values every client is configured with — no ambient IConfiguration lookup that a different host
        // could satisfy differently. Singleton because BearerTokenHandler is; the store finds the current
        // request through IHttpContextAccessor instead of capturing a scope (see HttpContextApiTokenStore).
        services.TryAddSingleton<IApiTokenStore>(provider => new HttpContextApiTokenStore(
            provider.GetRequiredService<IHttpContextAccessor>(),
            configuration,
            environment));

        services.AddTransient<BearerTokenHandler>();

        var useMocks = ApiConfiguration.UseMocks(configuration);
        var baseAddress = ApiConfiguration.ResolveBaseAddress(configuration, environment);

        // Eager, so a deployment that carries the development token dies at startup with a message naming
        // the key, instead of quietly acting as that token's user on its first request.
        _ = ApiConfiguration.ResolveAccessToken(configuration, environment);

        void Configure(HttpClient client) => client.BaseAddress = baseAddress;

        // Registered in both modes: Components/Pages/DogProfile.razor injects this type directly, and
        // leaving it out of the mock branch would fail that page with a DI error instead of its
        // "profile not found" card.
        services.AddHttpClient<DoggoDexApiClient>(Configure)
            .AddHttpMessageHandler<BearerTokenHandler>();

        // Sign-in and registration, in both modes and deliberately WITHOUT the bearer handler: these two
        // endpoints are anonymous, and sending whatever token the current request carries would be pointless
        // at best. No mock implementation exists on purpose — see IAuthApi.
        services.AddHttpClient<IAuthApi, HttpAuthApi>(Configure);

        if (useMocks)
        {
            services.AddSingleton<IProfileApi, MockProfileApi>();
            services.AddSingleton<IReviewApi, MockReviewApi>();

            return services;
        }

        services.AddHttpClient<IProfileApi, HttpProfileApi>(Configure)
            .AddHttpMessageHandler<BearerTokenHandler>();

        services.AddHttpClient<IReviewApi, HttpReviewApi>(Configure)
            .AddHttpMessageHandler<BearerTokenHandler>();

        return services;
    }
}
