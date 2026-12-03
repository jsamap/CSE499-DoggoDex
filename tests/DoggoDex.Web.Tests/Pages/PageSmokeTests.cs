using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using DoggoDex.Shared.Models;
using DoggoDex.Shared.Profiles;
using DoggoDex.Web.Api;
using DoggoDex.Web.Tests.Components;
using DoggoDex.Web.Tests.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace DoggoDex.Web.Tests.Pages;

/// <summary>
/// Every route, over HTTP, in the app's default (mock) configuration: the smoke test that says a page still
/// answers, still has its heading, and still reads the API it is supposed to.
/// </summary>
/// <remarks>
/// These are HTTP tests rather than component tests on purpose: a page's route, its status code, its
/// redirect and its form handler are all things that only exist once the app is running. What is inside the
/// markup is covered by the component tests in <c>Components/</c>.
/// </remarks>
public class PageSmokeTests
{
    [Theory]
    [InlineData("/")]
    [InlineData("/search")]
    [InlineData("/login")]
    [InlineData("/register")]
    [InlineData("/not-found")]
    public async Task EachPage_Answers200_AndHasExactlyOneH1(string path)
    {
        using var app = new WebApp();
        using var browser = app.CreateBrowser();

        var response = await browser.GetAsync(path);
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, Regex.Matches(html, "<h1").Count);
    }

    [Fact]
    public async Task TheHomePage_NamesTheSite_AndOffersASearchBox()
    {
        using var app = new WebApp();
        using var browser = app.CreateBrowser();

        var html = await browser.GetStringAsync("/");

        Assert.Contains("DoggoDex", html, StringComparison.Ordinal);
        Assert.Contains("href=\"/search\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Search_BrowsesEveryProfile_AsCards()
    {
        using var app = new WebApp();
        using var browser = app.CreateBrowser();

        // Browse mode (no query) is the state that always has rows with the mock data source, so a hit here
        // also proves the page can render a card: the slug link and the search box.
        var html = await browser.GetStringAsync("/search");

        Assert.Matches("href=\"/p/[^\"]+\"", html);
        Assert.Contains("name=\"q\"", html, StringComparison.Ordinal);
        Assert.Contains("Browsing all profiles", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AProfilePage_Renders_AndIsLinkedFromSearch()
    {
        using var app = new WebApp();
        using var browser = app.CreateBrowser();

        var searchHtml = await browser.GetStringAsync("/search");
        var slug = Regex.Match(searchHtml, "href=\"/p/(?<slug>[^\"]+)\"").Groups["slug"].Value;
        Assert.False(string.IsNullOrWhiteSpace(slug));

        var response = await browser.GetAsync($"/p/{slug}");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Reviews", html, StringComparison.Ordinal);
        Assert.Equal(1, Regex.Matches(html, "<h1").Count);
    }

    [Fact]
    public async Task AnUnknownProfileSlug_IsA404_ThatSaysSo()
    {
        using var app = new WebApp();
        using var browser = app.CreateBrowser();

        var response = await browser.GetAsync($"/p/nobody-here-{Guid.NewGuid():N}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains(
            "Sorry, the content you are looking for does not exist.",
            await response.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnEstablishmentPage_Renders_ForAKnownId()
    {
        var establishments = new FakeEstablishmentApi();
        using var app = SignIn.App(new FakeAuthApi(), new FakeOwnerApi(), new FakeDogApi(), establishments);
        using var browser = app.CreateBrowser();

        var html = await browser.GetStringAsync($"/establishments/{establishments.StoredId}");

        Assert.Contains("Pet policy", html, StringComparison.Ordinal);
        Assert.Equal(1, Regex.Matches(html, "<h1").Count);
    }

    [Fact]
    public async Task TheAccountPage_SendsASignedOutVisitorToSignIn_AndComesBackHere()
    {
        using var app = new WebApp();
        using var browser = app.CreateBrowser();

        var response = await browser.GetAsync("/profile");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var location = response.Headers.Location!.ToString();
        Assert.Contains("/login", location, StringComparison.Ordinal);
        Assert.Contains("returnUrl=%2Fprofile", location, StringComparison.Ordinal);
    }


    [Fact]
    public async Task PostingAReview_WithTheAntiforgeryToken_ReachesTheApiAndRedirects()
    {
        var auth = new FakeAuthApi();
        var reviewApi = new FakeReviewApi();

        using var app = new WebApp(services =>
        {
            services.AddSingleton<IAuthApi>(auth);
            services.AddSingleton<IReviewApi>(reviewApi);
        });

        using var browser = await SignIn.BrowserAsync(app, auth);

        var searchHtml = await browser.GetStringAsync("/search");
        var slug = Regex.Match(searchHtml, "href=\"/p/(?<slug>[^\"]+)\"").Groups["slug"].Value;

        var response = await BrowserForms.SubmitAsync(
            browser,
            $"/p/{slug}",
            "write-review",
            new Dictionary<string, string>
            {
                ["leashManners"] = "5",
                ["noiseControl"] = "5",
                ["socialReactivity"] = "5",
                ["ownerAttentiveness"] = "4",
                ["cleanliness"] = "4",
                ["WrittenFeedback"] = "Posted by the smoke test."
            });

        // Post/redirect/get: the visitor lands back on the review list, and the API saw the request.
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var posted = Assert.Single(reviewApi.Posts);
        Assert.Equal(5, posted.LeashManners);
        Assert.Equal(4, posted.Cleanliness);
        Assert.Equal("Posted by the smoke test.", posted.WrittenFeedback);
    }

    [Fact]
    public async Task PostingAReview_WithoutTheAntiforgeryToken_IsRefused()
    {
        var auth = new FakeAuthApi();
        var reviewApi = new FakeReviewApi();

        using var app = new WebApp(services =>
        {
            services.AddSingleton<IAuthApi>(auth);
            services.AddSingleton<IReviewApi>(reviewApi);
        });

        using var browser = await SignIn.BrowserAsync(app, auth);

        var searchHtml = await browser.GetStringAsync("/search");
        var slug = Regex.Match(searchHtml, "href=\"/p/(?<slug>[^\"]+)\"").Groups["slug"].Value;

        var response = await browser.PostAsync(
            $"/p/{slug}",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["_handler"] = "write-review",
                ["leashManners"] = "5",
                ["noiseControl"] = "5",
                ["socialReactivity"] = "5",
                ["ownerAttentiveness"] = "5",
                ["cleanliness"] = "5"
            }));

        // The framework rejects the post before the page (and therefore the API) ever sees it.
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(reviewApi.Posts);
    }

    [Fact]
    public async Task WhenTheApiIsUnreachable_SearchSaysSo_AndInventsNoProfiles()
    {
        // The real client throws HttpRequestException when the API is down, and that is what this stands in
        // for. (Api:UseMocks cannot be flipped once Program has read it, so the client is replaced instead.)
        using var app = new WebApp(services =>
            services.AddSingleton<IProfileApi>(new UnreachableProfileApi()));
        using var browser = app.CreateBrowser();

        var html = await browser.GetStringAsync("/search");

        Assert.Contains("We couldn't run that search.", html, StringComparison.Ordinal);
        Assert.Contains("The search service is unreachable right now.", html, StringComparison.Ordinal);
        Assert.Contains("Try again", html, StringComparison.Ordinal);
        // No mock profile leaked in to fill the gap.
        Assert.DoesNotContain("href=\"/p/", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhenTheApiIsUnreachable_AProfilePageSaysSo_Too()
    {
        using var app = new WebApp(services =>
            services.AddSingleton<IProfileApi>(new UnreachableProfileApi()));
        using var browser = app.CreateBrowser();

        var html = await browser.GetStringAsync("/p/camila-reyes-vvk7c");

        Assert.Contains("We couldn't load this profile.", html, StringComparison.Ordinal);
        Assert.Contains("Try again", html, StringComparison.Ordinal);
    }

    /// <summary>
    /// A profile API that fails the way the real one does behind a stopped API: the same exception
    /// <c>HttpProfileApi</c> throws, so the page takes the branch it would take in production.
    /// </summary>
    private sealed class UnreachableProfileApi : IProfileApi
    {
        public Task<DoggoDex.Shared.Search.SearchResponse> SearchAsync(
            string? q,
            DoggoDex.Shared.Search.ProfileTypeFilter type = DoggoDex.Shared.Search.ProfileTypeFilter.All,
            int page = 1,
            int pageSize = 20,
            CancellationToken cancellationToken = default) =>
            throw new HttpRequestException("Connection refused (api is down).");

        public Task<ProfileLookupResponse?> GetProfileAsync(
            string slug,
            CancellationToken cancellationToken = default) =>
            throw new HttpRequestException("Connection refused (api is down).");
    }
}
