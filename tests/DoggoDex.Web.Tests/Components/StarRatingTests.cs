using DoggoDex.Web.Components.Shared;

namespace DoggoDex.Web.Tests.Components;

/// <summary>
/// <c>StarRating</c> decides how a rating reads. A profile with no reviews has <c>AverageRating == null</c> on
/// the API, and that must not render as "0.0 out of 5" — it has to say so, and it has to say "1 review" for
/// one and "17 reviews" for many.
/// </summary>
public class StarRatingTests
{
    [Fact]
    public async Task NoRating_SaysSoInsteadOfShowingZeroStars()
    {
        var html = await ComponentRenderer.RenderAsync<StarRating>(
            ComponentTestData.Parameters(("Value", null), ("Count", null)));

        Assert.Contains("No reviews yet", html, StringComparison.Ordinal);
        Assert.DoesNotContain("0.0", html, StringComparison.Ordinal);
        Assert.DoesNotContain("★", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AZeroReviewCount_AlsoMeansNoReviews()
    {
        // A profile whose average survived a review being deleted: null value, count 0.
        var html = await ComponentRenderer.RenderAsync<StarRating>(
            ComponentTestData.Parameters(("Value", 0.0), ("Count", 0)));

        Assert.Contains("No reviews yet", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OneReview_IsSingular()
    {
        var html = await ComponentRenderer.RenderAsync<StarRating>(
            ComponentTestData.Parameters(("Value", 5.0), ("Count", 1)));

        Assert.Contains("5.0 · 1 review", html, StringComparison.Ordinal);
        Assert.DoesNotContain("1 reviews", html, StringComparison.Ordinal);
        Assert.Contains("from 1 review\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ManyReviews_ArePlural()
    {
        var html = await ComponentRenderer.RenderAsync<StarRating>(
            ComponentTestData.Parameters(("Value", 4.6), ("Count", 17)));

        Assert.Contains("4.6 · 17 reviews", html, StringComparison.Ordinal);
        Assert.Contains("from 17 reviews", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheStars_AreDecorative_AndTheLabelCarriesTheMeaning()
    {
        var html = await ComponentRenderer.RenderAsync<StarRating>(
            ComponentTestData.Parameters(("Value", 3.4), ("Count", 2)));

        // Razor escapes non-ASCII, so the glyphs are numeric entities in the markup: decode before counting.
        var text = ComponentTestData.HtmlDecode(html);

        // Five glyphs, rounded from 3.4 → 3 filled and 2 empty, hidden from assistive tech...
        Assert.Equal(3, CountOccurrences(text, "★"));
        Assert.Equal(2, CountOccurrences(text, "☆"));
        // ...and one accessible label that says the same thing in words.
        Assert.Contains("aria-hidden=\"true\"", html, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"3.4 out of 5 stars from 2 reviews\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutACount_TheLabelOmitsTheReviewWords()
    {
        var html = await ComponentRenderer.RenderAsync<StarRating>(
            ComponentTestData.Parameters(("Value", 4.0), ("Count", null)));

        Assert.Contains("aria-label=\"4 out of 5 stars\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("review", html, StringComparison.Ordinal);
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var index = text.IndexOf(value, StringComparison.Ordinal);

        while (index >= 0)
        {
            count++;
            index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal);
        }

        return count;
    }
}
