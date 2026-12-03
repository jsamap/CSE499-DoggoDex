using DoggoDex.Shared.Models;
using DoggoDex.Web.Components.Reviews;

namespace DoggoDex.Web.Tests.Components;

/// <summary>
/// <c>ReviewCard</c> renders one review. The API returns no reviewer name, so the card leans on the reviewer
/// type badge and the score; a pending review has to say that only its author can see it, and a review with
/// no written feedback must not leave an empty paragraph behind.
/// </summary>
public class ReviewCardTests
{
    [Fact]
    public async Task AnApprovedReview_ShowsItsTypeScoreAndEveryMetric()
    {
        var html = await ComponentRenderer.RenderAsync<ReviewCard>(
            ComponentTestData.Parameters(("Review", ComponentTestData.Review(score: 4, type: ReviewerType.Owner))));
        var text = ComponentTestData.HtmlDecode(html);

        Assert.Contains("Owner", text, StringComparison.Ordinal);
        Assert.Contains("4.00 / 5", text, StringComparison.Ordinal);
        Assert.Contains("Nov 2, 2026", text, StringComparison.Ordinal);

        foreach (var metric in DoggoDex.Web.Reviews.RatingMetrics.All)
        {
            Assert.Contains(metric.Label, text, StringComparison.Ordinal);
        }

        // Nothing to moderate: no badge, and nothing about moderation in the markup.
        Assert.DoesNotContain("Awaiting moderation", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APendingReview_SaysOnlyItsAuthorCanSeeIt()
    {
        var html = await ComponentRenderer.RenderAsync<ReviewCard>(
            ComponentTestData.Parameters(("Review", ComponentTestData.Review(
                status: ModerationStatus.Pending))));

        var text = ComponentTestData.HtmlDecode(html);

        // The API only ever returns a pending review to its author, so the badge is the honest thing to show.
        Assert.Contains("Awaiting moderation — only you can see this", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ABusinessReview_IsLabelledBusiness()
    {
        var html = await ComponentRenderer.RenderAsync<ReviewCard>(
            ComponentTestData.Parameters(("Review", ComponentTestData.Review(type: ReviewerType.Business))));

        Assert.Contains("Business", html, StringComparison.Ordinal);
        Assert.Contains(">B<", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WrittenFeedback_IsRenderedAsWritten()
    {
        var html = await ComponentRenderer.RenderAsync<ReviewCard>(
            ComponentTestData.Parameters(("Review", ComponentTestData.Review(
                feedback: "Lovely dog.\nWould walk again."))));

        var text = ComponentTestData.HtmlDecode(html);

        Assert.Contains("Lovely dog.", text, StringComparison.Ordinal);
        // whitespace-pre-line keeps the author's line break; the newline itself survives in the text.
        Assert.Contains("whitespace-pre-line", html, StringComparison.Ordinal);
        Assert.Contains("Would walk again.", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NoWrittenFeedback_AddsNoEmptyParagraph()
    {
        var html = await ComponentRenderer.RenderAsync<ReviewCard>(
            ComponentTestData.Parameters(("Review", ComponentTestData.Review(feedback: "   "))));

        Assert.DoesNotContain("whitespace-pre-line", html, StringComparison.Ordinal);
    }
}
