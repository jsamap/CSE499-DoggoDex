using DoggoDex.Web.Components.Shared;

namespace DoggoDex.Web.Tests.Components;

/// <summary>
/// <c>PhotoField</c> is the whole photo UI on all three editors: what the profile shows now, a file input to replace
/// it, and the limits. Its job is to make the two states a visitor meets — "there is a photo", "there is not" —
/// obvious, and to give the field the ids its hint and its error are announced through.
/// </summary>
public class PhotoFieldTests
{
    [Fact]
    public async Task AProfileWithAPhoto_ShowsIt_WithAltTextAndASize()
    {
        var html = await ComponentRenderer.RenderAsync<PhotoField>(ComponentTestData.Parameters(
            ("Label", "Your photo"),
            ("Id", "owner-photo"),
            ("CurrentUrl", "https://api.test/api/photos/abc.png"),
            ("AltText", "Ada Lovelace's profile photo")));

        // Width and height are given so the row does not jump once the bytes arrive; alt text describes the subject.
        Assert.Contains("src=\"https://api.test/api/photos/abc.png\"", html, StringComparison.Ordinal);
        Assert.Contains("alt=\"Ada Lovelace&#x27;s profile photo\"", html, StringComparison.Ordinal);
        Assert.Contains("loading=\"lazy\"", html, StringComparison.Ordinal);
        Assert.Contains("width=\"96\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AProfileWithoutAPhoto_SaysSo_InsteadOfShowingABrokenImage()
    {
        var html = await ComponentRenderer.RenderAsync<PhotoField>(ComponentTestData.Parameters(
            ("Label", "Your photo"),
            ("Id", "owner-photo")));

        Assert.DoesNotContain("<img", html, StringComparison.Ordinal);
        Assert.Contains("No photo", html, StringComparison.Ordinal);
        Assert.Contains("Adding one is optional", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheInput_IsAFileInput_ThatAcceptsOnlyTheTwoTypesTheApiStores()
    {
        var html = await ComponentRenderer.RenderAsync<PhotoField>(ComponentTestData.Parameters(
            ("Label", "Your dog's photo"),
            ("Id", "dog-photo")));

        Assert.Contains("type=\"file\"", html, StringComparison.Ordinal);
        Assert.Contains("accept=\"image/jpeg,image/png\"", html, StringComparison.Ordinal);
        // The name is the multipart field the page reads back with PhotoForm.ChosenFile.
        Assert.Contains("name=\"Photo\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"dog-photo\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheLimits_AreStated_AndReferredToByTheInput()
    {
        var html = await ComponentRenderer.RenderAsync<PhotoField>(ComponentTestData.Parameters(
            ("Label", "Your photo"),
            ("Id", "owner-photo")));

        Assert.Contains("A JPEG or a PNG, up to 2 MB", html, StringComparison.Ordinal);
        Assert.Contains("id=\"owner-photo-hint\"", html, StringComparison.Ordinal);
        Assert.Contains("aria-describedby=\"owner-photo-hint\"", html, StringComparison.Ordinal);
        // Nothing has gone wrong, so the input is not marked invalid and no alert is rendered.
        Assert.DoesNotContain("aria-invalid", html, StringComparison.Ordinal);
        Assert.DoesNotContain("role=\"alert\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARefusal_IsAnAlert_ThatTheInputPointsAt()
    {
        var html = await ComponentRenderer.RenderAsync<PhotoField>(ComponentTestData.Parameters(
            ("Label", "Your photo"),
            ("Id", "owner-photo"),
            ("Message", "That photo is larger than 2 MB. Choose a smaller one.")));

        Assert.Contains("role=\"alert\"", html, StringComparison.Ordinal);
        Assert.Contains("That photo is larger than 2 MB", html, StringComparison.Ordinal);
        Assert.Contains("aria-invalid=\"true\"", html, StringComparison.Ordinal);
        // The hint stays described too: the file input keeps both explanations rather than swapping one for the
        // other as the message appears.
        Assert.Contains("aria-describedby=\"owner-photo-hint owner-photo-error\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"owner-photo-error\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACurrentPhoto_SaysThatChoosingAnotherReplacesIt()
    {
        var html = await ComponentRenderer.RenderAsync<PhotoField>(ComponentTestData.Parameters(
            ("Label", "Your photo"),
            ("Id", "owner-photo"),
            ("CurrentUrl", "https://api.test/api/photos/abc.png")));

        Assert.Contains("Replace this photo", html, StringComparison.Ordinal);
        Assert.Contains("Choosing another replaces it", html, StringComparison.Ordinal);
    }
}
