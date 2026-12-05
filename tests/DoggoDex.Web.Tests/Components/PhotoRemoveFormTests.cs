using DoggoDex.Web.Components.Shared;

namespace DoggoDex.Web.Tests.Components;

/// <summary>
/// <c>PhotoRemoveForm</c> exists as a component of its own for one reason: it has to be a separate submission from
/// the details form beside it. A form inside a form is not HTML, and one submission must not both save the details
/// and delete the photo — so what is asserted here is that it is a form, that it carries nothing but the button,
/// and that it says what the button does.
/// </summary>
/// <remarks>
/// What a rendered page adds on top — <c>method="post"</c> and the hidden <c>_handler</c> that routes this post back
/// to <c>Submit</c>, which only exist once a page is served through an endpoint — is asserted
/// where it exists, in <c>ProfilePhotoPageTests</c>. Rendering the component on its own cannot show them, and a test
/// that pretended otherwise would be asserting on the framework rather than on the component.
/// </remarks>
public class PhotoRemoveFormTests
{
    [Fact]
    public async Task ItIsASubmissionOfItsOwn_RatherThanPartOfTheDetailsForm()
    {
        var html = await ComponentRenderer.RenderAsync<PhotoRemoveForm>(
            ComponentTestData.Parameters(("FormName", "remove-owner-photo")));

        Assert.Contains("<form", html, StringComparison.Ordinal);
        // One form, not two, and no fields of the details form inside it: this post carries the button alone.
        Assert.Equal(1, html.Split("<form").Length - 1);
        Assert.DoesNotContain("name=\"Name\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("name=\"Bio\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ItOffersOneButton_AndSaysWhatRemovingMeans()
    {
        var html = await ComponentRenderer.RenderAsync<PhotoRemoveForm>(
            ComponentTestData.Parameters(("FormName", "remove-dog-photo")));

        Assert.Contains("Remove photo", html, StringComparison.Ordinal);
        Assert.Contains("type=\"submit\"", html, StringComparison.Ordinal);
        Assert.Equal(1, html.Split("type=\"submit\"").Length - 1);
        // The consequence is spelled out: the bytes are deleted, not merely unlinked.
        Assert.Contains("The photo is deleted", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFailure_IsAnnounced_BesideTheButton()
    {
        var html = await ComponentRenderer.RenderAsync<PhotoRemoveForm>(ComponentTestData.Parameters(
            ("FormName", "remove-owner-photo"),
            ("Message", "The photo could not be removed. Try again.")));

        Assert.Contains("role=\"alert\"", html, StringComparison.Ordinal);
        Assert.Contains("The photo could not be removed. Try again.", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NothingWrong_MeansNoAlert()
    {
        var html = await ComponentRenderer.RenderAsync<PhotoRemoveForm>(
            ComponentTestData.Parameters(("FormName", "remove-owner-photo")));

        Assert.DoesNotContain("role=\"alert\"", html, StringComparison.Ordinal);
    }
}

