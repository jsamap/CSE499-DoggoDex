using System.Net;
using DoggoDex.Shared.Models;
using DoggoDex.Shared.Profiles;
using DoggoDex.Web.Api;
using DoggoDex.Web.Tests.Testing;

namespace DoggoDex.Web.Tests.Account;

/// <summary>
/// <c>/profile/dogs/new</c> and <c>/profile/dogs/{id}</c>: adding, editing and removing one dog. Each test drives
/// the form the way a browser does, so what is asserted is the request the API would receive.
/// </summary>
public class DogEditorTests
{
    private static readonly Guid StoredDogId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    [Fact]
    public async Task AnAnonymousVisitor_AddDog_IsSentToSignIn_WithTheFormAsTheReturnUrl()
    {
        using var app = new WebApp();
        using var browser = app.CreateBrowser();

        var response = await browser.GetAsync("/profile/dogs/new");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(
            "/login?returnUrl=%2Fprofile%2Fdogs%2Fnew&reason=required",
            response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task AnOwnerWithoutAProfile_IsSentToCreateOneFirst()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi();
        using var app = SignIn.App(auth, owner, new FakeDogApi());
        using var browser = await SignIn.BrowserAsync(app, auth);

        var html = await browser.GetStringAsync("/profile/dogs/new");

        // The API answers 400 "Create an owner profile before adding a dog."; the page offers that step instead.
        Assert.Contains("Create your owner profile first", html, StringComparison.Ordinal);
        Assert.DoesNotContain("name=\"Name\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddingADog_PostsIt_AndReturnsToTheProfile()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi { MineResult = new(AccountOutcomeStatus.Saved, FakeOwnerApi.Owner()) };
        var dogs = new FakeDogApi();
        using var app = SignIn.App(auth, owner, dogs);
        using var browser = await SignIn.BrowserAsync(app, auth);

        var response = await BrowserForms.SubmitAsync(
            browser,
            "/profile/dogs/new",
            "dog",
            new Dictionary<string, string>
            {
                ["Name"] = "Sky",
                ["Breed"] = "Labrador",
                ["Age"] = "4",
                ["ProfilePhotoUrl"] = ""
            });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/profile", response.Headers.Location?.OriginalString);

        var request = Assert.Single(dogs.Creates);
        Assert.Equal("Sky", request.Name);
        Assert.Equal("Labrador", request.Breed);
        Assert.Equal(4, request.Age);
        Assert.Null(request.ProfilePhotoUrl);
        Assert.Empty(dogs.Updates);
    }

    [Fact]
    public async Task AnEmptyName_IsRejectedWithoutCallingTheApi()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi { MineResult = new(AccountOutcomeStatus.Saved, FakeOwnerApi.Owner()) };
        var dogs = new FakeDogApi();
        using var app = SignIn.App(auth, owner, dogs);
        using var browser = await SignIn.BrowserAsync(app, auth);

        var response = await BrowserForms.SubmitAsync(
            browser,
            "/profile/dogs/new",
            "dog",
            new Dictionary<string, string> { ["Name"] = "" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(dogs.Creates);
        Assert.Contains("Enter your dog", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAgeThatIsNotANumber_IsRejectedWithoutCallingTheApi()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi { MineResult = new(AccountOutcomeStatus.Saved, FakeOwnerApi.Owner()) };
        var dogs = new FakeDogApi();
        using var app = SignIn.App(auth, owner, dogs);
        using var browser = await SignIn.BrowserAsync(app, auth);

        var response = await BrowserForms.SubmitAsync(
            browser,
            "/profile/dogs/new",
            "dog",
            new Dictionary<string, string> { ["Name"] = "Sky", ["Age"] = "four" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(dogs.Creates);
        Assert.Contains("whole number of years", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheEditPage_ShowsTheDogsCurrentDetails()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi { MineResult = new(AccountOutcomeStatus.Saved, FakeOwnerApi.Owner()) };
        var dogs = new FakeDogApi();
        using var app = SignIn.App(auth, owner, dogs);
        using var browser = await SignIn.BrowserAsync(app, auth);

        var html = await browser.GetStringAsync($"/profile/dogs/{StoredDogId}");

        Assert.Contains("value=\"Sky\"", html, StringComparison.Ordinal);
        Assert.Contains("value=\"Labrador\"", html, StringComparison.Ordinal);
        Assert.Contains("I want to remove Sky", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditingADog_PutsTheChanges_AndReturnsToTheProfile()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi { MineResult = new(AccountOutcomeStatus.Saved, FakeOwnerApi.Owner()) };
        var dogs = new FakeDogApi();
        using var app = SignIn.App(auth, owner, dogs);
        using var browser = await SignIn.BrowserAsync(app, auth);

        var response = await BrowserForms.SubmitAsync(
            browser,
            $"/profile/dogs/{StoredDogId}",
            "dog",
            new Dictionary<string, string> { ["Name"] = "Sky II", ["Age"] = "5" });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/profile", response.Headers.Location?.OriginalString);

        var request = Assert.Single(dogs.Updates);
        Assert.Equal("Sky II", request.Name);
        Assert.Equal(5, request.Age);
        Assert.Empty(dogs.Creates);
    }

    [Fact]
    public async Task RemovingADog_DeletesIt_AndReturnsToTheProfile()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi { MineResult = new(AccountOutcomeStatus.Saved, FakeOwnerApi.Owner()) };
        var dogs = new FakeDogApi();
        using var app = SignIn.App(auth, owner, dogs);
        using var browser = await SignIn.BrowserAsync(app, auth);

        var response = await BrowserForms.SubmitAsync(
            browser,
            $"/profile/dogs/{StoredDogId}",
            "remove-dog",
            new Dictionary<string, string> { ["Name"] = "Sky" });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/profile", response.Headers.Location?.OriginalString);
        Assert.True(dogs.Deleted);
        Assert.Empty(dogs.Updates);
    }

    [Fact]
    public async Task AnotherOwnersDog_GetsAnExplanation_InsteadOfAnEditForm()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi { MineResult = new(AccountOutcomeStatus.Saved, FakeOwnerApi.Owner()) };
        var dogs = new FakeDogApi { OwnerId = Guid.NewGuid() };
        using var app = SignIn.App(auth, owner, dogs);
        using var browser = await SignIn.BrowserAsync(app, auth);

        var html = await browser.GetStringAsync($"/profile/dogs/{StoredDogId}");

        Assert.Contains("This dog is on another owner", html, StringComparison.Ordinal);
        Assert.DoesNotContain("name=\"Name\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnUnknownDog_IsA404()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi { MineResult = new(AccountOutcomeStatus.Saved, FakeOwnerApi.Owner()) };
        using var app = SignIn.App(auth, owner, new FakeDogApi());
        using var browser = await SignIn.BrowserAsync(app, auth);

        var response = await browser.GetAsync($"/profile/dogs/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ACommunityAccount_CannotOwnADog_AndIsToldWhy()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi();
        var dogs = new FakeDogApi();
        using var app = SignIn.App(auth, owner, dogs);
        using var browser = await SignIn.BrowserAsync(app, auth, UserRole.Community, "neighbour@example.test");

        var html = await browser.GetStringAsync("/profile/dogs/new");

        Assert.Contains("Dog profiles belong to Owner accounts", html, StringComparison.Ordinal);
        Assert.Contains("href=\"/search\"", html, StringComparison.Ordinal);
        Assert.Empty(dogs.Creates);
        Assert.Equal(0, owner.Reads);
    }
}
