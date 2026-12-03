using DoggoDex.Shared.Models;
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

    private static Task<string> RenderAsync(
        FakeReviewApi api,
        double? averageRating = null,
        int reviewCount = 0) =>
        ComponentRenderer.RenderAsync<ReviewSection>(
            ComponentTestData.Parameters(
                ("Target", Target),
                ("AverageRating", averageRating),
                ("ReviewCount", reviewCount)),
            services => services.AddSingleton<IReviewApi>(api));
}
