using System.Net;
using DoggoDex.Shared.Models;
using DoggoDex.Shared.Profiles;
using DoggoDex.Web.Api;
using DoggoDex.Web.Tests.Testing;

namespace DoggoDex.Web.Tests.Account;

/// <summary>
/// <c>/profile</c> — the page that decides whether a new account ever becomes part of the directory. The
/// assertions are about what a browser receives (status, redirect, rendered form), because that is what decides
/// whether someone can finish signing up.
/// </summary>
public class MyProfilePageTests
{
    [Fact]
    public async Task AnAnonymousVisitor_IsSentToSignIn_AndComesBackHere()
    {
        using var app = new WebApp();
        using var browser = app.CreateBrowser();

        var response = await browser.GetAsync("/profile");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/login?returnUrl=%2Fprofile&reason=required", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task AnOwnerWithoutAProfile_IsGivenTheFormThatCreatesOne()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi();
        using var app = SignIn.App(auth, owner, new FakeDogApi());
        using var browser = await SignIn.BrowserAsync(app, auth);

        var html = await browser.GetStringAsync("/profile");

        // Signing up creates the login only: this page is where the profile comes from.
        Assert.Contains("Create your owner profile", html, StringComparison.Ordinal);
        Assert.Contains("name=\"Name\"", html, StringComparison.Ordinal);
        Assert.Equal(1, owner.Reads);
    }

    [Fact]
    public async Task AnOwnerWithAProfile_SeesThePublicLink_AndTheirDogs()
    {
        var auth = new FakeAuthApi();
        var dog = FakeOwnerApi.Dog();
        var owner = new FakeOwnerApi { MineResult = new(AccountOutcomeStatus.Saved, FakeOwnerApi.Owner(dogs: dog)) };
        using var app = SignIn.App(auth, owner, new FakeDogApi());
        using var browser = await SignIn.BrowserAsync(app, auth);

        var html = await browser.GetStringAsync("/profile");

        Assert.Contains("/p/ada-lovelace", html, StringComparison.Ordinal);
        Assert.Contains("/p/sky-the-lab", html, StringComparison.Ordinal);
        Assert.Contains($"/profile/dogs/{dog.Id}", html, StringComparison.Ordinal);
        Assert.Contains("Edit your details", html, StringComparison.Ordinal);
        Assert.Contains("Add a dog", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SavingTheForm_OnAnAccountWithoutAProfile_CreatesOne_AndRedirects()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi();
        using var app = SignIn.App(auth, owner, new FakeDogApi());
        using var browser = await SignIn.BrowserAsync(app, auth);

        var response = await BrowserForms.SubmitAsync(
            browser,
            "/profile",
            "save-owner",
            new Dictionary<string, string>
            {
                ["Name"] = "Ada Lovelace",
                ["Bio"] = "Two walks a day.",
                ["ProfilePhotoUrl"] = ""
            });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/profile", response.Headers.Location?.OriginalString);

        var request = Assert.Single(owner.Creates);
        Assert.Equal("Ada Lovelace", request.Name);
        Assert.Equal("Two walks a day.", request.Bio);
        Assert.Null(request.ProfilePhotoUrl);
        Assert.Empty(owner.Updates);
    }

    [Fact]
    public async Task SavingTheForm_OnAnAccountWithAProfile_UpdatesInsteadOfCreating()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi { MineResult = new(AccountOutcomeStatus.Saved, FakeOwnerApi.Owner()) };
        using var app = SignIn.App(auth, owner, new FakeDogApi());
        using var browser = await SignIn.BrowserAsync(app, auth);

        var response = await BrowserForms.SubmitAsync(
            browser,
            "/profile",
            "save-owner",
            new Dictionary<string, string> { ["Name"] = "Ada L." });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("Ada L.", Assert.Single(owner.Updates).Name);
        Assert.Empty(owner.Creates);
    }

    [Fact]
    public async Task AnEmptyName_IsRejectedWithoutCallingTheApi()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi();
        using var app = SignIn.App(auth, owner, new FakeDogApi());
        using var browser = await SignIn.BrowserAsync(app, auth);

        var response = await BrowserForms.SubmitAsync(
            browser,
            "/profile",
            "save-owner",
            new Dictionary<string, string> { ["Name"] = "   " });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(owner.Creates);
        Assert.Contains(
            "Enter the name to show on your profile.",
            await response.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARejectedSave_ShowsTheApisOwnMessage_AndKeepsWhatWasTyped()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi
        {
            SaveResult = new AccountOutcome<OwnerResponse>(
                AccountOutcomeStatus.Conflict,
                Message: "You already have an owner profile.")
        };
        using var app = SignIn.App(auth, owner, new FakeDogApi());
        using var browser = await SignIn.BrowserAsync(app, auth);

        var response = await BrowserForms.SubmitAsync(
            browser,
            "/profile",
            "save-owner",
            new Dictionary<string, string> { ["Name"] = "Ada Lovelace" });

        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("You already have an owner profile.", html, StringComparison.Ordinal);
        Assert.Contains("value=\"Ada Lovelace\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACommunityAccount_LearnsWhatItCanDo_AndIsLinkedToSearch()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi();
        using var app = SignIn.App(auth, owner, new FakeDogApi());
        using var browser = await SignIn.BrowserAsync(app, auth, UserRole.Community, "neighbour@example.test");

        var html = await browser.GetStringAsync("/profile");

        Assert.Contains("all set", html, StringComparison.Ordinal);
        Assert.Contains("review dogs and owners", html, StringComparison.Ordinal);
        Assert.Contains("href=\"/search\"", html, StringComparison.Ordinal);

        // Only an Owner has an owner profile; asking for one with any other role would be a 403.
        Assert.Equal(0, owner.Reads);
    }

    [Fact]
    public async Task AnEstablishmentAccount_IsGivenTheBusinessForm_NotTheOwnerOne()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi();
        var establishments = new FakeEstablishmentApi();
        using var app = SignIn.App(auth, owner, new FakeDogApi(), establishments);
        using var browser = await SignIn.BrowserAsync(app, auth, UserRole.Establishment, "cafe@example.test");

        var html = await browser.GetStringAsync("/profile");

        // E1c: a business account maintains its own profile (pet policy, perks) on this page.
        Assert.Contains("Create your business profile", html, StringComparison.Ordinal);
        Assert.Contains("name=\"PetPolicy\"", html, StringComparison.Ordinal);
        Assert.Equal(1, establishments.MineReads);

        // Only an Owner has an owner profile and only an Owner has dogs; asking would be a 403.
        Assert.Equal(0, owner.Reads);
    }

    [Fact]
    public async Task AnUnreachableApi_IsACardWithAnExplanation_NotAnError()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi
        {
            MineResult = new AccountOutcome<OwnerResponse>(
                AccountOutcomeStatus.Unavailable,
                Message: "The profile service answered 503.")
        };
        using var app = SignIn.App(auth, owner, new FakeDogApi());
        using var browser = await SignIn.BrowserAsync(app, auth);

        var response = await browser.GetAsync("/profile");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("load your profile.", html, StringComparison.Ordinal);
        Assert.Contains("The profile service answered 503.", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ThePage_NeverRendersTheApiToken()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi { MineResult = new(AccountOutcomeStatus.Saved, FakeOwnerApi.Owner()) };
        using var app = SignIn.App(auth, owner, new FakeDogApi());
        using var browser = await SignIn.BrowserAsync(app, auth);

        var html = await browser.GetStringAsync("/profile");

        // A JWT shape, not the letters "eyJ": the page's antiforgery field is a long base64 blob and can
        // contain those three characters by chance, which would make a literal check flaky.
        Assert.DoesNotMatch(@"eyJ[A-Za-z0-9_-]{5,}\.[A-Za-z0-9_-]{5,}\.", html);
        Assert.DoesNotContain("Bearer ", html, StringComparison.Ordinal);
    }
}

