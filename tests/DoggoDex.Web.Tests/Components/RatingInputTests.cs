using DoggoDex.Web.Components.Shared;
using DoggoDex.Web.Reviews;

namespace DoggoDex.Web.Tests.Components;

/// <summary>
/// <c>RatingInput</c> is the score row of the review form: a fieldset whose legend is the metric's label and
/// whose radios carry the metric's key as their name (the server reads the form back by that name).
/// </summary>
public class RatingInputTests
{
    private static readonly RatingMetric Metric = RatingMetrics.All[0];   // leashManners

    [Fact]
    public async Task ItRendersOneRadioPerStep_UnderTheMetricsOwnName()
    {
        var html = await ComponentRenderer.RenderAsync<RatingInput>(
            ComponentTestData.Parameters(("Metric", Metric), ("Value", 0)));

        for (var score = 1; score <= RatingMetrics.Max; score++)
        {
            Assert.Contains($"name=\"{Metric.Key}\" value=\"{score}\"", html, StringComparison.Ordinal);
        }

        Assert.Equal(RatingMetrics.Max, RadioTags(html).Count);
    }

    [Fact]
    public async Task TheLegendAndHint_AreTheMetrics()
    {
        var html = await ComponentRenderer.RenderAsync<RatingInput>(
            ComponentTestData.Parameters(("Metric", Metric), ("Value", 0)));

        Assert.Contains("<legend", html, StringComparison.Ordinal);
        Assert.Contains(Metric.Label, html, StringComparison.Ordinal);
        Assert.Contains(Metric.Hint, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheChosenScore_IsChecked_AndNothingElseIs()
    {
        var html = await ComponentRenderer.RenderAsync<RatingInput>(
            ComponentTestData.Parameters(("Metric", Metric), ("Value", 3)));

        // Five radios, exactly one checked: without this the form would post nothing back on a re-render.
        var radios = RadioTags(html);
        Assert.Equal(RatingMetrics.Max, radios.Count);

        var checkedRadios = radios.Where(IsChecked).ToList();
        Assert.Single(checkedRadios);
        Assert.Contains("value=\"3\"", checkedRadios[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithNoScoreYet_NothingIsChecked()
    {
        var html = await ComponentRenderer.RenderAsync<RatingInput>(
            ComponentTestData.Parameters(("Metric", Metric), ("Value", 0)));

        // Counted on the input tags, not the markup: the Tailwind class list carries "has-checked:" too.
        Assert.DoesNotContain(RadioTags(html), IsChecked);
    }

    /// <summary>Just the <c>&lt;input&gt;</c> tags, so a class name cannot be mistaken for an attribute.</summary>
    private static List<string> RadioTags(string html) =>
        System.Text.RegularExpressions.Regex.Matches(html, "<input[^>]*>")
            .Select(match => match.Value)
            .ToList();

    private static bool IsChecked(string tag) =>
        System.Text.RegularExpressions.Regex.IsMatch(tag, @"\schecked(=|\s|>)");
}
