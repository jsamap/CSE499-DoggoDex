using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DoggoDex.Web.Api;

/// <summary>
/// Registers every API client the pages talk to, so each new endpoint shares one definition of "mocks or
/// real" instead of growing another copy of the if/else. All of them get the one base address from
/// <see cref="ApiConfiguration.ResolveBaseAddress"/> and the one bearer-token handler,
/// <see cref="BearerTokenHandler"/>.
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

        // Sign-in and registration, in both modes and deliberately WITHOUT the bearer handler: these two
        // endpoints are anonymous, and sending whatever token the current request carries would be pointless
        // at best. No mock implementation exists on purpose — see IAuthApi.
        services.AddHttpClient<IAuthApi, HttpAuthApi>(Configure);

        // The account pages' own writes (owner profile, dogs), in both modes and, like IAuthApi, with no mock
        // implementation: a fake would "save" a dog into a list no other page, no search result and no public
        // profile can see, which is a worse answer than the sign-in prompt these pages give while mocks are on
        // (nobody can sign in without a real API, so the pages are unreachable in that mode anyway).
        services.AddHttpClient<IOwnerApi, HttpOwnerApi>(Configure)
            .AddHttpMessageHandler<BearerTokenHandler>();

        services.AddHttpClient<IDogApi, HttpDogApi>(Configure)
            .AddHttpMessageHandler<BearerTokenHandler>();

        // The business profile: the editor on /profile and the public /establishments/{id} page. No mock either,
        // and here the argument is even stronger — the public page is anonymous on the API, so a mock would show
        // a business that exists nowhere, to a visitor who is not signed in and therefore cannot be told so.
        services.AddHttpClient<IEstablishmentApi, HttpEstablishmentApi>(Configure)
            .AddHttpMessageHandler<BearerTokenHandler>();



        if (useMocks)
        {
            services.AddSingleton<IProfileApi, MockProfileApi>();
            services.AddSingleton<IReviewApi, MockReviewApi>();

            // Photos are the account writes' case (see above), with one difference worth the registration: the
            // mock reproduces the API's rules — magic bytes, 2 MB, ten per account — so the upload field can be
            // exercised, and previewed, with mocks on. Its URLs are data: URIs, because a mock has no endpoint to
            // serve the bytes from.
            services.AddSingleton<IPhotoApi, MockPhotoApi>();

            return services;
        }

        services.AddHttpClient<IProfileApi, HttpProfileApi>(Configure)
            .AddHttpMessageHandler<BearerTokenHandler>();

        services.AddHttpClient<IReviewApi, HttpReviewApi>(Configure)
            .AddHttpMessageHandler<BearerTokenHandler>();

        // Photos. The upload is multipart and the attach calls answer 204, so this is an HttpClient client of its
        // own rather than a JSON helper on one of the account clients — and it takes the same bearer handler, so a
        // signed-out visitor is redirected to /login instead of being shown "that file is not a JPEG".
        services.AddHttpClient<IPhotoApi, HttpPhotoApi>(Configure)
            .AddHttpMessageHandler<BearerTokenHandler>();

        return services;
    }
}
