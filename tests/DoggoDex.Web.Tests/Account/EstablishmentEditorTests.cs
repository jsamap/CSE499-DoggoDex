using System.Net;
using DoggoDex.Shared.Establishments;
using DoggoDex.Shared.Models;
using DoggoDex.Web.Api;
using DoggoDex.Web.Tests.Testing;

namespace DoggoDex.Web.Tests.Account;

/// <summary>
/// The business half of <c>/profile</c>: an Establishment account creating its profile the first time and
/// editing it afterwards. The assertions are about what a browser receives — status, redirect, the form's own
/// limits — because that is what decides whether a business can get its pet policy in front of anyone.
/// </summary>
/// <remarks>
/// The posted values are read by hand from the request (the page renders statically), so these tests submit the
/// real form through <see cref="BrowserForms"/> rather than calling a private method: that is the only way to
/// find out whether the two halves agree on the field names.
/// </remarks>
public class EstablishmentEditorTests
{
    [Fact]
    public async Task AnEstablishmentWithoutAProfile_IsGivenTheFormThatCreatesOne()
    {
        var auth = new FakeAuthApi();
        var establishments = new FakeEstablishmentApi();
        using var app = SignIn.App(auth, new FakeOwnerApi(), new FakeDogApi(), establishments);
        using var browser = await SignIn.BrowserAsync(app, auth, UserRole.Establishment, "cafe@example.test");

        var html = await browser.GetStringAsync("/profile");

        Assert.Contains("Create your business profile", html, StringComparison.Ordinal);
        Assert.Contains("name=\"Name\"", html, StringComparison.Ordinal);

        // The three things a business is here to publish (Requirement 7).
        Assert.Contains("name=\"PetPolicy\"", html, StringComparison.Ordinal);
        Assert.Contains("name=\"PerksDescription\"", html, StringComparison.Ordinal);
        Assert.Contains("Perks for well-reviewed dogs", html, StringComparison.Ordinal);
        Assert.Equal(1, establishments.MineReads);
    }

    [Fact]
    public async Task TheForm_ShowsTheApisLengthLimits()
    {
        var auth = new FakeAuthApi();
        using var app = SignIn.App(auth, new FakeOwnerApi(), new FakeDogApi(), new FakeEstablishmentApi());
        using var browser = await SignIn.BrowserAsync(app, auth, UserRole.Establishment, "cafe@example.test");

        var html = await browser.GetStringAsync("/profile");

        // EstablishmentUpsertRequest: Name 150, PetPolicy 500, PerksDescription 1000. The attribute stops a browser
        // from typing past the limit; the hint says so before it is reached. The photo is a file, so it has no
        // length limit to state here — PhotoUploads.MaxBytes is enforced on the file itself.
        Assert.Contains("maxlength=\"150\"", html, StringComparison.Ordinal);
        Assert.Contains("maxlength=\"500\"", html, StringComparison.Ordinal);
        Assert.Contains("maxlength=\"1000\"", html, StringComparison.Ordinal);
        Assert.Contains("Up to 150 characters.", html, StringComparison.Ordinal);
        Assert.Contains("Up to 500 characters.", html, StringComparison.Ordinal);
        Assert.Contains("Up to 1000 characters.", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SavingTheForm_OnAnAccountWithoutAProfile_CreatesOne_AndRedirects()
    {
        var auth = new FakeAuthApi();
        var establishments = new FakeEstablishmentApi();
        using var app = SignIn.App(auth, new FakeOwnerApi(), new FakeDogApi(), establishments);
        using var browser = await SignIn.BrowserAsync(app, auth, UserRole.Establishment, "cafe@example.test");

        var response = await BrowserForms.SubmitAsync(
            browser,
            "/profile",
            "save-establishment",
            new Dictionary<string, string>
            {
                ["Name"] = "Barking Lot Café",
                ["PetPolicy"] = "Dogs welcome on the terrace.",
                ["PerksDescription"] = "A free pup cup for a five-star review."
            });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/profile", response.Headers.Location?.OriginalString);

        var request = Assert.Single(establishments.Creates);
        Assert.Equal("Barking Lot Café", request.Name);
        Assert.Equal("Dogs welcome on the terrace.", request.PetPolicy);
        Assert.Equal("A free pup cup for a five-star review.", request.PerksDescription);
        Assert.Null(request.ProfilePhotoUrl);
        Assert.Empty(establishments.Updates);
    }

    [Fact]
    public async Task SavingTheForm_OnAnAccountWithAProfile_UpdatesInsteadOfCreating()
    {
        var auth = new FakeAuthApi();
        var establishments = new FakeEstablishmentApi();
        establishments.MineResult = establishments.Saved();
        using var app = SignIn.App(auth, new FakeOwnerApi(), new FakeDogApi(), establishments);
        using var browser = await SignIn.BrowserAsync(app, auth, UserRole.Establishment, "cafe@example.test");

        var response = await BrowserForms.SubmitAsync(
            browser,
            "/profile",
            "save-establishment",
            new Dictionary<string, string>
            {
                ["Name"] = "Barking Lot Café",
                ["PetPolicy"] = "Now dog-free indoors.",
                ["PerksDescription"] = "A free pup cup."
            });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("Now dog-free indoors.", Assert.Single(establishments.Updates).PetPolicy);
        Assert.Empty(establishments.Creates);
    }

    [Fact]
    public async Task AnExistingProfile_FillsTheForm_AndOffersThePublicAddress()
    {
        var auth = new FakeAuthApi();
        var establishments = new FakeEstablishmentApi();
        establishments.MineResult = establishments.Saved();
        using var app = SignIn.App(auth, new FakeOwnerApi(), new FakeDogApi(), establishments);
        using var browser = await SignIn.BrowserAsync(app, auth, UserRole.Establishment, "cafe@example.test");

        var html = await browser.GetStringAsync("/profile");

        Assert.Contains("Edit your business profile", html, StringComparison.Ordinal);
        Assert.Contains("Dogs welcome on the terrace.", html, StringComparison.Ordinal);
        Assert.Contains("A free pup cup", html, StringComparison.Ordinal);

        // E1c: the editor is where the shareable address comes from, absolute so it can be pasted anywhere.
        Assert.Contains("Share this page", html, StringComparison.Ordinal);
        Assert.Contains($"/establishments/{establishments.StoredId}", html, StringComparison.Ordinal);
        Assert.Contains($"http://localhost/establishments/{establishments.StoredId}", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ABlankName_IsRejectedWithoutCallingTheApi()
    {
        var auth = new FakeAuthApi();
        var establishments = new FakeEstablishmentApi();
        using var app = SignIn.App(auth, new FakeOwnerApi(), new FakeDogApi(), establishments);
        using var browser = await SignIn.BrowserAsync(app, auth, UserRole.Establishment, "cafe@example.test");

        var response = await BrowserForms.SubmitAsync(
            browser,
            "/profile",
            "save-establishment",
            new Dictionary<string, string> { ["Name"] = "   ", ["PetPolicy"] = "Dogs welcome." });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(establishments.Creates);
        Assert.Contains(
            "Enter the name of your business.",
            await response.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Name", 151)]
    [InlineData("PerksDescription", 1001)]
    public async Task TextPastTheApisLimit_IsRejectedWithoutCallingTheApi(string field, int length)
    {
        var auth = new FakeAuthApi();
        var establishments = new FakeEstablishmentApi();
        using var app = SignIn.App(auth, new FakeOwnerApi(), new FakeDogApi(), establishments);
        using var browser = await SignIn.BrowserAsync(app, auth, UserRole.Establishment, "cafe@example.test");

        var fields = new Dictionary<string, string>
        {
            ["Name"] = field == "Name" ? new string('n', length) : "Barking Lot Café",
            ["PerksDescription"] = field == "PerksDescription" ? new string('p', length) : ""
        };

        var response = await BrowserForms.SubmitAsync(browser, "/profile", "save-establishment", fields);
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(establishments.Creates);
        Assert.Contains("characters or fewer.", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARejectedSave_ShowsTheApisOwnMessage_AndKeepsWhatWasTyped()
    {
        var auth = new FakeAuthApi();
        var establishments = new FakeEstablishmentApi
        {
            SaveResult = new AccountOutcome<EstablishmentResponse>(
                AccountOutcomeStatus.Conflict,
                Message: "You already have an establishment profile.")
        };
        using var app = SignIn.App(auth, new FakeOwnerApi(), new FakeDogApi(), establishments);
        using var browser = await SignIn.BrowserAsync(app, auth, UserRole.Establishment, "cafe@example.test");

        var response = await BrowserForms.SubmitAsync(
            browser,
            "/profile",
            "save-establishment",
            new Dictionary<string, string>
            {
                ["Name"] = "Barking Lot Café",
                ["PetPolicy"] = "Dogs welcome on the terrace."
            });

        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("You already have an establishment profile.", html, StringComparison.Ordinal);

        // The typed name survives, HTML-encoded (é becomes &#xE9;): a rejected save must not lose input.
        Assert.Contains("value=\"Barking Lot Caf", html, StringComparison.Ordinal);
        Assert.Contains("Dogs welcome on the terrace.", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARefusedPhotoUrl_IsExplainedUnderTheFileInput_NotAsAGenericFailure()
    {
        var auth = new FakeAuthApi();
        var establishments = new FakeEstablishmentApi();
        establishments.MineResult = establishments.Saved();

        // What the API answers when it refuses the photo URL already stored on the row: a field-level error with a
        // generic title, which is all the page used to render.
        establishments.SaveResult = new AccountOutcome<EstablishmentResponse>(
            AccountOutcomeStatus.Invalid,
            Message: "One or more validation errors occurred.",
            Errors: new Dictionary<string, string[]>
            {
                ["ProfilePhotoUrl"] =
                    ["Use a photo uploaded from your profile page. A business photo must be one this site stored."]
            });
        using var app = SignIn.App(auth, new FakeOwnerApi(), new FakeDogApi(), establishments);
        using var browser = await SignIn.BrowserAsync(app, auth, UserRole.Establishment, "cafe@example.test");

        var response = await BrowserForms.SubmitAsync(
            browser,
            "/profile",
            "save-establishment",
            new Dictionary<string, string>
            {
                ["Name"] = "Barking Lot Café",
                ["PetPolicy"] = "Dogs welcome on the terrace."
            });

        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // The form has no URL field to put this on any more (the photo is a file input), so it has to appear on the
        // photo field itself — otherwise the visitor sees only the generic sentence and cannot tell what to change.
        Assert.Contains("id=\"business-photo-error\"", html, StringComparison.Ordinal);
        Assert.Contains(
            "Use a photo uploaded from your profile page.",
            html,
            StringComparison.Ordinal);

        // And the input says it is described by it, so a screen reader reads the reason with the control.
        Assert.Contains(
            "aria-describedby=\"business-photo-hint business-photo-error\"",
            html,
            StringComparison.Ordinal);

        // A field the message is not about keeps its own quiet.
        Assert.DoesNotContain("id=\"business-policy-error\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnOwnerAccount_IsNeverAskedForABusinessProfile()

    {
        var auth = new FakeAuthApi();
        var establishments = new FakeEstablishmentApi();
        using var app = SignIn.App(auth, new FakeOwnerApi(), new FakeDogApi(), establishments);
        using var browser = await SignIn.BrowserAsync(app, auth);

        var html = await browser.GetStringAsync("/profile");

        Assert.Contains("Create your owner profile", html, StringComparison.Ordinal);
        Assert.DoesNotContain("business profile", html, StringComparison.Ordinal);
        Assert.Equal(0, establishments.MineReads);
    }

    [Fact]
    public async Task ThePage_NeverRendersTheApiToken()
    {
        var auth = new FakeAuthApi();
        var establishments = new FakeEstablishmentApi();
        establishments.MineResult = establishments.Saved();
        using var app = SignIn.App(auth, new FakeOwnerApi(), new FakeDogApi(), establishments);
        using var browser = await SignIn.BrowserAsync(app, auth, UserRole.Establishment, "cafe@example.test");

        var html = await browser.GetStringAsync("/profile");

        // A JWT shape, not the letters "eyJ": the antiforgery field is a long base64 blob that can contain them.
        Assert.DoesNotMatch(@"eyJ[A-Za-z0-9_-]{5,}\.[A-Za-z0-9_-]{5,}\.", html);
        Assert.DoesNotContain("Bearer ", html, StringComparison.Ordinal);
    }
}
