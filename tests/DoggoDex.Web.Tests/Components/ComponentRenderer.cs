using DoggoDex.Shared.Models;
using DoggoDex.Shared.Reviews;
using DoggoDex.Web.Api;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DoggoDex.Web.Tests.Components;

/// <summary>
/// Renders one Razor component to HTML, the way the server does for a static page, so a component can be
/// asserted on without a browser.
/// </summary>
/// <remarks>
/// <para>
/// This is <see cref="HtmlRenderer"/> from the shared framework — the same renderer that produces the static
/// SSR markup — rather than bUnit. That keeps the test project's package list exactly as the sprint allows
/// (no new packages), and it means the assertions are about the HTML a user receives rather than about a
/// component's object graph. bUnit would have added a dependency for convenience this does not need.
/// </para>
/// <para>
/// A component that does async work in <c>OnInitializedAsync</c> is awaited before the HTML is read, which is
/// how the pages behave too: the first byte a visitor gets already contains the loaded list.
/// </para>
/// </remarks>
internal static class ComponentRenderer
{
    /// <summary>Renders <typeparamref name="TComponent"/> with <paramref name="parameters"/>.</summary>
    /// <param name="parameters">The component's parameters.</param>
    /// <param name="configureServices">Extra services, e.g. the fake API a component talks to.</param>
    /// <param name="uri">
    /// The address the component believes it is rendering at. The default is a search page; a component that
    /// reads the query string (paging, sorting) is rendered at the address under test instead.
    /// </param>
    public static async Task<string> RenderAsync<TComponent>(
        Dictionary<string, object?>? parameters = null,
        Action<IServiceCollection>? configureServices = null,
        string? uri = null)
        where TComponent : IComponent
    {
        var services = new ServiceCollection();
        services.AddLogging();
        // ReviewForm reads the posted scores through this; the other components ignore it.
        services.AddHttpContextAccessor();
        services.AddSingleton<NavigationManager>(new TestNavigationManager(uri ?? "http://localhost/search"));

        configureServices?.Invoke(services);

        using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());

        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await renderer.RenderComponentAsync<TComponent>(
                ParameterView.FromDictionary(parameters ?? []));

            return output.ToHtmlString();
        });
    }
}

/// <summary>
/// A <see cref="NavigationManager"/> that knows one address and never navigates: the components under test
/// read the current URL (for paging) but none of them is expected to leave the page here.
/// </summary>
internal sealed class TestNavigationManager : NavigationManager
{
    public TestNavigationManager(string uri = "http://localhost/search") => Initialize("http://localhost/", uri);

    protected override void NavigateToCore(string uri, bool forceLoad) =>
        throw new InvalidOperationException(
            $"A component under test tried to navigate to '{uri}'. Assert on the rendered links instead.");

    protected override void NavigateToCore(string uri, NavigationOptions options) =>
        NavigateToCore(uri, options.ForceLoad);
}

/// <summary>Shared helpers for the component tests: parameters, an encoded-URL check, and review builders.</summary>
internal static class ComponentTestData
{
    public static Dictionary<string, object?> Parameters(params (string Name, object? Value)[] values) =>
        values.ToDictionary(value => value.Name, value => value.Value);

    /// <summary>Decodes the markup Razor produced, so a test can look for a character rather than its entity.</summary>
    public static string HtmlDecode(string html) => System.Net.WebUtility.HtmlDecode(html);

    public static ReviewResponse Review(
        int score = 4,
        ModerationStatus status = ModerationStatus.Approved,
        ReviewerType type = ReviewerType.Owner,
        string? feedback = null) => new()
    {
        Id = Guid.NewGuid(),
        ReviewerId = Guid.NewGuid(),
        ReviewerType = type,
        DogId = Guid.NewGuid(),
        LeashManners = score,
        NoiseControl = score,
        SocialReactivity = score,
        OwnerAttentiveness = score,
        Cleanliness = score,
        OverallRating = score,
        WrittenFeedback = feedback,
        CreatedAt = new DateTime(2026, 11, 2, 12, 0, 0, DateTimeKind.Utc),
        ModerationStatus = status
    };
}
