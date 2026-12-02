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
        // Built from the configuration and environment this method was given, so the store answers from exactly
        // the values every client is configured with — no ambient IConfiguration lookup that a different host
        // could satisfy differently. TryAdd, so the sign-in flow (DOG-11) can replace the store later.
        services.TryAddSingleton<IApiTokenStore>(new ConfiguredApiTokenStore(configuration, environment));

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
