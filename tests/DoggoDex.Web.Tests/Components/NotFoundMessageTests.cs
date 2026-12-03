using DoggoDex.Web.Components.Shared;

namespace DoggoDex.Web.Tests.Components;

/// <summary>
/// <c>NotFoundMessage</c> is the one "nothing here" block, shared by the 404 page and an unknown profile slug
/// so the two read the same. Its heading is an <c>h1</c> on purpose: the layout focuses the page after a
/// navigation, and a heading is what it focuses.
/// </summary>
public class NotFoundMessageTests
{
    [Fact]
    public async Task ByDefault_ItExplainsAndOffersASearch()
    {
        var html = await ComponentRenderer.RenderAsync<NotFoundMessage>();
        var text = ComponentTestData.HtmlDecode(html);

        Assert.Contains("<h1", html, StringComparison.Ordinal);
        Assert.Contains("Not found", text, StringComparison.Ordinal);
        Assert.Contains("Sorry, the content you are looking for does not exist.", text, StringComparison.Ordinal);
        Assert.Contains("href=\"/search\"", html, StringComparison.Ordinal);
        Assert.Contains("Search profiles", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ItCanBeGivenAProfileSpecificWording()
    {
        var html = await ComponentRenderer.RenderAsync<NotFoundMessage>(
            ComponentTestData.Parameters(
                ("Title", "No such dog"),
                ("Message", "That profile may have been removed."),
                ("ShowSearchLink", false)));
        var text = ComponentTestData.HtmlDecode(html);

        Assert.Contains("No such dog", text, StringComparison.Ordinal);
        Assert.Contains("That profile may have been removed.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("href=\"/search\"", html, StringComparison.Ordinal);
    }
}
