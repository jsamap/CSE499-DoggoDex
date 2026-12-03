using System.Net;
using DoggoDex.Shared.Establishments;
using DoggoDex.Shared.Models;
using DoggoDex.Web.Api;
using DoggoDex.Web.Tests.Testing;

namespace DoggoDex.Web.Tests.Account;

/// <summary>
/// <c>/establishments/{id}</c> — the public page of one business. It is the only page in the app an
/// <b>anonymous</b> visitor can read (the API marks <c>GET api/establishments/{id}</c> <c>[AllowAnonymous]</c>),
/// so these tests are as much about who is <i>not</i> offered an edit link as about what is rendered.
/// </summary>
public class EstablishmentProfilePageTests
{
    [Fact]
    public async Task AnUnknownId_IsAnsweredWith404()
    {
        var establishments = new FakeEstablishmentApi();
        using var app = SignIn.App(new FakeAuthApi(), new FakeOwnerApi(), new FakeDogApi(), establishments);
        using var browser = app.CreateBrowser();

        var response = await browser.GetAsync($"/establishments/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        // The status page re-executes NotFound.razor, which is the page a visitor actually sees.
        Assert.Contains(
            "Sorry, the content you are looking for does not exist.",
            await response.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASignedOutVisitor_SeesThePetPolicyAndPerks()
    {
        var establishments = new FakeEstablishmentApi();
        using var app = SignIn.App(new FakeAuthApi(), new FakeOwnerApi(), new FakeDogApi(), establishments);
        using var browser = app.CreateBrowser();

        var html = await browser.GetStringAsync($"/establishments/{establishments.StoredId}");

        // The name is HTML-encoded by Blazor (é becomes &#xE9;), so only the ASCII part is asserted.
        Assert.Contains("Barking Lot Caf", html, StringComparison.Ordinal);
        Assert.Contains("Dogs welcome on the terrace.", html, StringComparison.Ordinal);
        Assert.Contains("A free pup cup for a dog whose owner leaves a review.", html, StringComparison.Ordinal);
        Assert.Contains("Pet policy", html, StringComparison.Ordinal);
        Assert.Contains("Perks for well-reviewed dogs", html, StringComparison.Ordinal);

        // Nothing to edit without an account, and no dead form: the sign-in prompt is the action here.
        Assert.DoesNotContain("/profile#business-profile", html, StringComparison.Ordinal);
        Assert.Contains("Own this business?", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASignedOutVisitor_IsInvitedToSignIn_AndComesBackToThisPage()
    {
        var establishments = new FakeEstablishmentApi();
        using var app = SignIn.App(new FakeAuthApi(), new FakeOwnerApi(), new FakeDogApi(), establishments);
        using var browser = app.CreateBrowser();

        var html = await browser.GetStringAsync($"/establishments/{establishments.StoredId}");

        Assert.Contains(
            $"/login?returnUrl=%2Festablishments%2F{establishments.StoredId}&amp;reason=required",
            html,
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(UserRole.Owner)]
    [InlineData(UserRole.Community)]
    public async Task AnOwnerOrCommunityAccount_GetsAReadOnlyView(UserRole role)
    {
        var auth = new FakeAuthApi();
        var establishments = new FakeEstablishmentApi();
        using var app = SignIn.App(auth, new FakeOwnerApi(), new FakeDogApi(), establishments);
        using var browser = await SignIn.BrowserAsync(app, auth, role, "reader@example.test");

        var html = await browser.GetStringAsync($"/establishments/{establishments.StoredId}");

        Assert.Contains("You're reading this page as a visitor", html, StringComparison.Ordinal);
        Assert.Contains("nothing to edit here", html, StringComparison.Ordinal);
        Assert.DoesNotContain("/profile#business-profile", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheOwningBusinessAccount_IsTheOnlyOneOfferedTheEditor()
    {
        var auth = new FakeAuthApi();
        var establishments = new FakeEstablishmentApi();
        using var app = SignIn.App(auth, new FakeOwnerApi(), new FakeDogApi(), establishments);
        using var browser = await SignIn.BrowserAsync(
            app,
            auth,
            UserRole.Establishment,
            "cafe@example.test",
            establishments.OwnerUserId);

        var html = await browser.GetStringAsync($"/establishments/{establishments.StoredId}");

        Assert.Contains("/profile#business-profile", html, StringComparison.Ordinal);
        Assert.Contains("This is your business page", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnotherBusinessAccount_SeesTheReadOnlyView()
    {
        var auth = new FakeAuthApi();
        var establishments = new FakeEstablishmentApi();
        using var app = SignIn.App(auth, new FakeOwnerApi(), new FakeDogApi(), establishments);
        using var browser = await SignIn.BrowserAsync(
            app,
            auth,
            UserRole.Establishment,
            "other@example.test",
            Guid.NewGuid());

        var html = await browser.GetStringAsync($"/establishments/{establishments.StoredId}");

        Assert.Contains("This page belongs to another business.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("/profile#business-profile", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnUnreachableApi_IsACardWithAnExplanation_NotAnError()
    {
        var establishments = new FakeEstablishmentApi
        {
            PublicResult = new AccountOutcome<EstablishmentResponse>(
                AccountOutcomeStatus.Unavailable,
                Message: "The profile service answered 503.")
        };
        using var app = SignIn.App(new FakeAuthApi(), new FakeOwnerApi(), new FakeDogApi(), establishments);
        using var browser = app.CreateBrowser();

        var response = await browser.GetAsync($"/establishments/{establishments.StoredId}");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("load this business profile.", html, StringComparison.Ordinal);
        Assert.Contains("The profile service answered 503.", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnEmptyPolicy_IsExplainedRatherThanLeftBlank()
    {
        var establishments = new FakeEstablishmentApi { PetPolicy = null, PerksDescription = null };
        using var app = SignIn.App(new FakeAuthApi(), new FakeOwnerApi(), new FakeDogApi(), establishments);
        using var browser = app.CreateBrowser();

        var html = await browser.GetStringAsync($"/establishments/{establishments.StoredId}");

        Assert.Contains("has not described its pet policy yet", html, StringComparison.Ordinal);
        Assert.Contains("No perks described yet.", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ThePage_NeverRendersTheApiToken()
    {
        var establishments = new FakeEstablishmentApi();
        using var app = SignIn.App(new FakeAuthApi(), new FakeOwnerApi(), new FakeDogApi(), establishments);
        using var browser = app.CreateBrowser();

        var html = await browser.GetStringAsync($"/establishments/{establishments.StoredId}");

        // A JWT shape, not the letters "eyJ": the antiforgery field is a long base64 blob that can contain them.
        Assert.DoesNotMatch(@"eyJ[A-Za-z0-9_-]{5,}\.[A-Za-z0-9_-]{5,}\.", html);
        Assert.DoesNotContain("Bearer ", html, StringComparison.Ordinal);
    }
}
