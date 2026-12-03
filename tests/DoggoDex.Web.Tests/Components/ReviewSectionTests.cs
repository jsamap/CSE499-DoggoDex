using DoggoDex.Shared.Models;
using DoggoDex.Shared.Reviews;
using DoggoDex.Web.Api;
using DoggoDex.Web.Components.Reviews;
using Microsoft.Extensions.DependencyInjection;

namespace DoggoDex.Web.Tests.Components;

/// <summary>
/// <c>ReviewSection</c> is the whole review half of a profile page: the aggregate, the list, the pager and the
/// write-a-review form. It is rendered here the way the page renders it, so what is asserted is the HTML a
/// visitor gets for each state — including the two that matter most: nothing yet, and the API being down.
/// </summary>
/// <remarks>
/// "A hidden review is never shown, and a pending one only to its author" is enforced by the API
/// (<c>ReviewsController</c> filters to approved rows), so it cannot be arranged from here by seeding a fake.
/// What this file can pin is the other half: when the API does send a pending review — which it only does to
/// its author — the card says so instead of pretending it is public.
/// </remarks>
public class ReviewSectionTests
{
    private static readonly ReviewTarget Target = ReviewTarget.Dog(Guid.Parse("11111111-1111-1111-1111-111111111111"));

    [Fact]
    public async Task WithNoReviews_ItSaysSo_AndStillOffersTheForm()
    {
        var api = new FakeReviewApi();

        var html = await RenderAsync(api);
        var text = ComponentTestData.HtmlDecode(html);

        Assert.Contains("No reviews yet.", text, StringComparison.Ordinal);
        Assert.Contains("Write a review", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Awaiting moderation", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhenTheApiIsDown_ItSaysSoAndOffersARetry_AndNoInventedReviews()
    {
        var api = new FakeReviewApi
        {
            Failure = new HttpRequestException("Connection refused.")
        };

        var html = await RenderAsync(api);
        var text = ComponentTestData.HtmlDecode(html);

        Assert.Contains("We couldn't load the reviews.", text, StringComparison.Ordinal);
        Assert.Contains("The review service is unreachable right now.", text, StringComparison.Ordinal);
        Assert.Contains("Try again", text, StringComparison.Ordinal);
        // Nothing was rendered from a fallback: an empty list, not a made-up one.
        Assert.DoesNotContain("No reviews yet.", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ATimeout_ReadsDifferentlyFromAnOutage()
    {
        var api = new FakeReviewApi { Failure = new TaskCanceledException("Too slow.") };

        var text = ComponentTestData.HtmlDecode(await RenderAsync(api));

        Assert.Contains("The review service took too long to answer.", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reviews_AreListed_WithTheAggregateAboveThem()
    {
        var api = new FakeReviewApi();
        api.Reviews.Add(ComponentTestData.Review(score: 5, feedback: "Five stars."));
        api.Reviews.Add(ComponentTestData.Review(score: 3, feedback: "Three stars."));

        var text = ComponentTestData.HtmlDecode(await RenderAsync(api, averageRating: 4.0, reviewCount: 2));

        Assert.Contains("Five stars.", text, StringComparison.Ordinal);
        Assert.Contains("Three stars.", text, StringComparison.Ordinal);
        // The profile's own aggregate (4.0 from the API) is what the heading shows, not the page average.
        Assert.Contains("4.0", text, StringComparison.Ordinal);
        Assert.Contains("2 reviews", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APendingReviewFromTheApi_IsLabelled_NotSilentlyPublished()
    {
        var api = new FakeReviewApi();
        api.Reviews.Add(ComponentTestData.Review(score: 2, status: ModerationStatus.Pending));

        var text = ComponentTestData.HtmlDecode(await RenderAsync(api, averageRating: null, reviewCount: 1));

        Assert.Contains("Awaiting moderation — only you can see this", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MoreThanOnePage_GetsAPager_WithTheCountInWords()
    {
        var api = new FakeReviewApi();

        for (var i = 1; i <= 7; i++)
        {
            api.Reviews.Add(ComponentTestData.Review(feedback: $"Review {i}"));
        }

        var text = ComponentTestData.HtmlDecode(await RenderAsync(api, averageRating: 4.0, reviewCount: 7));

        // Five per page by default: one page of five here, a second page waiting.
        Assert.Contains("Page 1 of 2", text, StringComparison.Ordinal);
        Assert.Contains("7 reviews", text, StringComparison.Ordinal);
        Assert.Contains("?page=2", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASignedOutVisitor_SeesNoForm_JustAnInvitationToSignIn()
    {
        var api = new FakeReviewApi { CanSubmitReviews = false };

        var text = ComponentTestData.HtmlDecode(await RenderAsync(api));

        Assert.Contains("Sign in to write a review", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Post review", text, StringComparison.Ordinal);
    }

    // --- DOG-22: sorting -----------------------------------------------------------------------------------

    private static readonly DateTime Day = new(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task ByDefault_TheNewestReviewComesFirst()
    {
        var api = new FakeReviewApi();
        api.Reviews.Add(Review(score: 5, "Oldest", Day));
        api.Reviews.Add(Review(score: 2, "Newest", Day.AddDays(2)));
        api.Reviews.Add(Review(score: 4, "Middle", Day.AddDays(1)));

        var text = ComponentTestData.HtmlDecode(await RenderAsync(api));

        Assert.True(Before(text, "Newest", "Middle"));
        Assert.True(Before(text, "Middle", "Oldest"));
        Assert.Contains("Showing Newest first.", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HighestRatedFirst_OrdersByScore_NotByDate()
    {
        var api = new FakeReviewApi();
        api.Reviews.Add(Review(score: 5, "Best", Day));
        api.Reviews.Add(Review(score: 2, "Worst", Day.AddDays(2)));
        api.Reviews.Add(Review(score: 4, "Middle", Day.AddDays(1)));

        var text = ComponentTestData.HtmlDecode(await RenderAsync(api, uri: "http://localhost/p/sky?sort=highest"));

        Assert.True(Before(text, "Best", "Middle"));
        Assert.True(Before(text, "Middle", "Worst"));
        Assert.Contains("Showing Highest rated first.", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LowestRatedFirst_OrdersByScore_NotByDate()
    {
        var api = new FakeReviewApi();
        api.Reviews.Add(Review(score: 5, "Best", Day));
        api.Reviews.Add(Review(score: 2, "Worst", Day.AddDays(2)));
        api.Reviews.Add(Review(score: 4, "Middle", Day.AddDays(1)));

        var text = ComponentTestData.HtmlDecode(await RenderAsync(api, uri: "http://localhost/p/sky?sort=lowest"));

        Assert.True(Before(text, "Worst", "Middle"));
        Assert.True(Before(text, "Middle", "Best"));
        Assert.Contains("Showing Lowest rated first.", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EqualScores_BreakTheTieByNewest_ThenById()
    {
        var older = Review(score: 4, "Tied older", Day, Guid.Parse("22222222-2222-2222-2222-222222222222"));
        var newer = Review(score: 4, "Tied newer", Day.AddDays(1), Guid.Parse("33333333-3333-3333-3333-333333333333"));

        // Same score and the same instant: only the id can separate them, and it must be the same way every time.
        var first = Review(score: 3, "Low id", Day, Guid.Parse("11111111-1111-1111-1111-111111111111"));
        var second = Review(score: 3, "High id", Day, Guid.Parse("99999999-9999-9999-9999-999999999999"));

        var api = new FakeReviewApi();
        api.Reviews.AddRange([older, first, newer, second]);

        var text = ComponentTestData.HtmlDecode(await RenderAsync(api, uri: "http://localhost/p/attic?sort=highest"));

        // Score first: the two 4s outrank the two 3s. Inside the 4s, the newer review leads.
        Assert.True(Before(text, "Tied newer", "Tied older"));
        Assert.True(Before(text, "Tied older", "Low id"));

        // Inside the 3s the instant is equal, so the lower id is listed first — and stably so.
        Assert.True(Before(text, "Low id", "High id"));
    }

    [Fact]
    public async Task AnUnknownOrMissingSortValue_IsNewestFirst()
    {
        var api = new FakeReviewApi();
        api.Reviews.Add(Review(score: 1, "Older", Day));
        api.Reviews.Add(Review(score: 5, "Newer", Day.AddDays(1)));

        var unknown = ComponentTestData.HtmlDecode(
            await RenderAsync(api, uri: "http://localhost/p/sky?sort=banana"));

        Assert.Contains("Showing Newest first.", unknown, StringComparison.Ordinal);
        Assert.True(Before(unknown, "Newer", "Older"));
    }

    [Fact]
    public async Task PagingKeepsTheSort_AndPagesTheSortedList()
    {
        var api = new FakeReviewApi();

        // Seven reviews, one per score step, so "lowest first" and "newest first" disagree completely.
        for (var i = 1; i <= 7; i++)
        {
            api.Reviews.Add(Review(score: i, $"Review {i}", Day.AddDays(i)));
        }

        var text = ComponentTestData.HtmlDecode(
            await RenderAsync(api, uri: "http://localhost/p/sky?sort=lowest&page=2"));

        // Five to a page: page 2 of the lowest-first order holds the two highest-scored reviews.
        Assert.Contains("Page 2 of 2", text, StringComparison.Ordinal);
        Assert.Contains("Review 6", text, StringComparison.Ordinal);
        Assert.Contains("Review 7", text, StringComparison.Ordinal);
        Assert.DoesNotContain(">Review 1<", text, StringComparison.Ordinal);

        // The pager links carry the sort; dropping it would silently reorder the list under the visitor.
        Assert.Contains("/p/sky?sort=lowest&page=2", text, StringComparison.Ordinal);
        Assert.Contains("/p/sky?sort=lowest", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheSortControl_IsALabelledGetForm_ThatSubmitsToTheBarePath()
    {
        var api = new FakeReviewApi();

        // Two pages, and the visitor is on the second one with a sort applied.
        for (var i = 1; i <= 7; i++)
        {
            api.Reviews.Add(Review(score: i, $"Review {i}", Day.AddDays(i)));
        }

        var html = await RenderAsync(api, uri: "http://localhost/p/sky?sort=highest&page=2");
        var text = ComponentTestData.HtmlDecode(html);

        // A real GET form: it works with scripting off, and the URL is the state. (Asserted on the tag itself
        // rather than on attribute order, which Razor does not promise.)
        var form = System.Text.RegularExpressions.Regex.Match(text, "<form[^>]*>").Value;
        Assert.Contains("method=\"get\"", form, StringComparison.Ordinal);
        Assert.Contains("action=\"/p/sky\"", form, StringComparison.Ordinal);
        Assert.DoesNotContain("blazor:onclick", html, StringComparison.Ordinal);

        // Labelled, and the control is 44px tall (min-h-11).
        Assert.Contains("for=\"review-sort\"", text, StringComparison.Ordinal);
        Assert.Contains("id=\"review-sort\" name=\"sort\"", text, StringComparison.Ordinal);
        Assert.Contains("min-h-11", text, StringComparison.Ordinal);

        Assert.Contains("value=\"newest\"", text, StringComparison.Ordinal);
        Assert.Contains("value=\"highest\"", text, StringComparison.Ordinal);
        Assert.Contains("value=\"lowest\"", text, StringComparison.Ordinal);
        Assert.Contains("Apply", text, StringComparison.Ordinal);

        // The current choice is the one the browser shows as selected.
        Assert.Matches("value=\"highest\"[^>]*selected", text);

        // Submitting starts at page 1: this form's action carries no ?page=2 (and no sort either — the form
        // supplies it). The write-a-review form further down keeps its own action; only this one matters here.
        Assert.DoesNotContain("action=\"/p/sky?", form, StringComparison.Ordinal);
    }

    /// <summary>True when <paramref name="first"/> appears before <paramref name="second"/> in the rendered page.</summary>
    private static bool Before(string text, string first, string second)
    {
        var firstAt = text.IndexOf(first, StringComparison.Ordinal);
        var secondAt = text.IndexOf(second, StringComparison.Ordinal);

        Assert.True(firstAt >= 0, $"'{first}' was not rendered at all.");
        Assert.True(secondAt >= 0, $"'{second}' was not rendered at all.");

        return firstAt < secondAt;
    }

    private static ReviewResponse Review(int score, string feedback, DateTime createdAt, Guid? id = null)
    {
        var review = ComponentTestData.Review(score: score, feedback: feedback);
        review.CreatedAt = createdAt;
        review.Id = id ?? review.Id;

        return review;
    }

    private static Task<string> RenderAsync(
        FakeReviewApi api,
        double? averageRating = null,
        int reviewCount = 0,
        string? uri = null) =>
        ComponentRenderer.RenderAsync<ReviewSection>(
            ComponentTestData.Parameters(
                ("Target", Target),
                ("AverageRating", averageRating),
                ("ReviewCount", reviewCount)),
            services => services.AddSingleton<IReviewApi>(api),
            uri);
}
