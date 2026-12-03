using DoggoDex.Shared.Search;
using DoggoDex.Web.Components.Profiles;

namespace DoggoDex.Web.Tests.Components;

/// <summary>
/// <c>SearchResultCard</c> is the one row of a search result. Its link has to point at the canonical
/// <c>/p/{slug}</c> address (that is what makes a shared URL work), the subtitle has to say what kind of
/// profile it is, and a profile without a photo still has to be recognisable.
/// </summary>
public class SearchResultCardTests
{
    [Fact]
    public async Task ADog_ShowsItsBreedAndOwner_AndLinksToItsSlug()
    {
        var html = await ComponentRenderer.RenderAsync<SearchResultCard>(
            ComponentTestData.Parameters(("Result", new SearchResultItem
            {
                Type = "Dog",
                Id = Guid.NewGuid(),
                Slug = "rex-the-hound",
                Name = "Rex",
                Breed = "Beagle",
                OwnerName = "Camila Reyes",
                AverageRating = 4.5,
                ReviewCount = 3
            })));

        // Razor escapes the "·" separators, so read the text rather than the markup here.
        var text = ComponentTestData.HtmlDecode(html);

        Assert.Contains("href=\"/p/rex-the-hound\"", html, StringComparison.Ordinal);
        Assert.Contains("Rex", text, StringComparison.Ordinal);
        Assert.Contains("Dog · Beagle · Owner: Camila Reyes", text, StringComparison.Ordinal);
        Assert.Contains("4.5 · 3 reviews", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnOwner_SaysOwner_AndShowsNoBreed()
    {
        var html = await ComponentRenderer.RenderAsync<SearchResultCard>(
            ComponentTestData.Parameters(("Result", new SearchResultItem
            {
                Type = "Owner",
                Id = Guid.NewGuid(),
                Slug = "camila-reyes",
                Name = "Camila Reyes"
            })));

        Assert.Contains("href=\"/p/camila-reyes\"", html, StringComparison.Ordinal);
        Assert.Contains(">Owner<", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Breed", html, StringComparison.Ordinal);
        // No reviews yet: the card says so rather than showing a bare zero.
        Assert.Contains("No reviews yet", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASlugWithCharactersThatNeedEscaping_IsEscaped()
    {
        var html = await ComponentRenderer.RenderAsync<SearchResultCard>(
            ComponentTestData.Parameters(("Result", new SearchResultItem
            {
                Type = "Owner",
                Id = Guid.NewGuid(),
                Slug = "zoë o'brien",
                Name = "Zoë O'Brien"
            })));

        // A slug with a space and an apostrophe must survive as a usable URL, not break the attribute.
        Assert.Contains("href=\"/p/zo%C3%AB%20o%27brien\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutAPhoto_TheInitialStandsIn_AndIsNotReadAloud()
    {
        var html = await ComponentRenderer.RenderAsync<SearchResultCard>(
            ComponentTestData.Parameters(("Result", new SearchResultItem
            {
                Type = "Owner",
                Id = Guid.NewGuid(),
                Slug = "solo",
                Name = "solo"
            })));

        Assert.DoesNotContain("<img", html, StringComparison.Ordinal);
        Assert.Contains(">S<", html, StringComparison.Ordinal);
        Assert.Contains("aria-hidden=\"true\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithAPhoto_ThereIsAnImageTag_WithNoAltTextToReadTwice()
    {
        var html = await ComponentRenderer.RenderAsync<SearchResultCard>(
            ComponentTestData.Parameters(("Result", new SearchResultItem
            {
                Type = "Dog",
                Id = Guid.NewGuid(),
                Slug = "rex",
                Name = "Rex",
                PhotoUrl = "https://images.example.test/rex.jpg"
            })));

        // alt="" on purpose: the name is already the link text beside it. Razor writes an empty attribute
        // without a value, so match the attribute name rather than the quoted form.
        Assert.Contains("src=\"https://images.example.test/rex.jpg\"", html, StringComparison.Ordinal);
        Assert.Matches("<img[^>]*\\salt[\\s>]", html);
        Assert.DoesNotMatch("<img[^>]*\\salt=\"[^\"]+\"", html);
    }
}
