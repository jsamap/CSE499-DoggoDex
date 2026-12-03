using System.Net;
using DoggoDex.Shared.Models;
using DoggoDex.Shared.Profiles;
using DoggoDex.Web.Api;
using DoggoDex.Web.Tests.Testing;

namespace DoggoDex.Web.Tests.Account;

/// <summary>
/// The photo half of the three editors, driven the way a browser drives them. What is asserted is what the API would
/// receive: one multipart save carrying the details and the file, then an upload and an attach — in that order,
/// because a photo is attached to the profile that was just saved.
/// </summary>
/// <remarks>
/// A separate class from the per-page tests because the story is the same on all three editors, and because these
/// tests are the ones that would catch a form that lost its <c>enctype</c>, a page that still offered a text box for
/// the URL, or an attach aimed at the wrong profile.
/// </remarks>
public class ProfilePhotoPageTests
{
    private static readonly Guid StoredDogId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    [Fact]
    public async Task NoEditorStillOffersAPhotoUrlTextBox()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi
        {
            MineResult = new(
                AccountOutcomeStatus.Saved,
                FakeOwnerApi.Owner(profilePhotoUrl: "https://api.test/owner.png"))
        };
        var dogs = new FakeDogApi { ProfilePhotoUrl = "https://api.test/dog.png" };
        using var app = SignIn.App(auth, owner, dogs);
        using var browser = await SignIn.BrowserAsync(app, auth);

        foreach (var url in new[] { "/profile", "/profile/dogs/new", $"/profile/dogs/{StoredDogId}" })
        {
            var html = await browser.GetStringAsync(url);

            // The URL is the API's to own: it is read back from the response and never typed by a person, so no
            // editor may post it — a form field would be the old free-text input coming back.
            Assert.DoesNotContain("name=\"ProfilePhotoUrl\"", html, StringComparison.Ordinal);
            Assert.Contains("type=\"file\"", html, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task EverySaveForm_IsMultipart_SoTheFileActuallyTravels()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi { MineResult = new(AccountOutcomeStatus.Saved, FakeOwnerApi.Owner()) };
        var establishment = new FakeEstablishmentApi { MineResult = new(AccountOutcomeStatus.Saved, new()) };
        using var ownerApp = SignIn.App(auth, owner, new FakeDogApi());
        using var ownerBrowser = await SignIn.BrowserAsync(ownerApp, auth);

        var ownerHtml = await ownerBrowser.GetStringAsync("/profile");
        var dogHtml = await ownerBrowser.GetStringAsync("/profile/dogs/new");

        using var businessApp = SignIn.App(auth, new FakeOwnerApi(), new FakeDogApi(), establishment);
        using var businessBrowser =
            await SignIn.BrowserAsync(businessApp, auth, UserRole.Establishment, "cafe@example.test");

        var businessHtml = await businessBrowser.GetStringAsync("/profile");

        // Without the encoding a browser posts the file's name and nothing else, which is the failure this whole
        // change exists to avoid — and one only a real multipart post would notice.
        Assert.Contains("enctype=\"multipart/form-data\"", ownerHtml, StringComparison.Ordinal);
        Assert.Contains("enctype=\"multipart/form-data\"", dogHtml, StringComparison.Ordinal);
        Assert.Contains("enctype=\"multipart/form-data\"", businessHtml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SavingAnOwnerProfile_UploadsThePhotoAndAttachesItToTheOwner()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi { MineResult = new(AccountOutcomeStatus.Saved, FakeOwnerApi.Owner()) };
        var photos = new FakePhotoApi();
        using var app = SignIn.App(auth, owner, new FakeDogApi(), photos: photos);
        using var browser = await SignIn.BrowserAsync(app, auth);

        var response = await BrowserForms.SubmitWithFileAsync(
            browser,
            "/profile",
            "save-owner",
            new Dictionary<string, string> { ["Name"] = "Ada Lovelace", ["Bio"] = "Two walks a day." },
            "Photo",
            FakePhotoApi.PngBytes());

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/profile", response.Headers.Location?.OriginalString);

        Assert.Equal("Ada Lovelace", Assert.Single(owner.Updates).Name);

        var upload = Assert.Single(photos.Uploads);
        Assert.Equal("photo.png", upload.FileName);
        Assert.Equal(16, upload.Length);

        // The id the upload answered with is the one that gets attached — not one the page made up.
        Assert.Equal(FakePhotoApi.UploadedId, Assert.Single(photos.OwnerAttaches));
    }

    [Fact]
    public async Task APostedPhotoUrl_IsIgnored_RatherThanTrusted()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi { MineResult = new(AccountOutcomeStatus.Saved, FakeOwnerApi.Owner()) };
        using var app = SignIn.App(auth, owner, new FakeDogApi());
        using var browser = await SignIn.BrowserAsync(app, auth);

        var response = await BrowserForms.SubmitAsync(
            browser,
            "/profile",
            "save-owner",
            new Dictionary<string, string>
            {
                ["Name"] = "Ada Lovelace",
                ["ProfilePhotoUrl"] = "https://evil.example.test/tracker.png"
            });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        // Anyone can post any field they like; the page must not publish a URL it was handed.
        Assert.Null(Assert.Single(owner.Updates).ProfilePhotoUrl);
    }

    [Fact]
    public async Task ARefusedPhoto_LeavesTheVisitorOnThePage_WithTheDetailsSaved()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi { MineResult = new(AccountOutcomeStatus.Saved, FakeOwnerApi.Owner()) };
        var photos = new FakePhotoApi
        {
            UploadResult = new PhotoOutcome(
                PhotoOutcomeStatus.TooMany,
                Message: "Each account may store up to 10 photos. Remove one before uploading another.")
        };
        using var app = SignIn.App(auth, owner, new FakeDogApi(), photos: photos);
        using var browser = await SignIn.BrowserAsync(app, auth);

        var response = await BrowserForms.SubmitWithFileAsync(
            browser,
            "/profile",
            "save-owner",
            new Dictionary<string, string> { ["Name"] = "Ada Lovelace" },
            "Photo",
            FakePhotoApi.PngBytes());

        // A redirect would look as if nothing had been saved; the details did save, so the page stays and says what
        // did not happen.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var html = await response.Content.ReadAsStringAsync();

        Assert.Contains("Your details were saved, but the photo was not.", html, StringComparison.Ordinal);
        Assert.Contains("Each account may store up to 10 photos.", html, StringComparison.Ordinal);
        Assert.Single(owner.Updates);
        Assert.Empty(photos.OwnerAttaches);
    }

    [Fact]
    public async Task AnOversizedPhoto_IsRefusedWithoutReachingTheApi()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi { MineResult = new(AccountOutcomeStatus.Saved, FakeOwnerApi.Owner()) };
        var photos = new FakePhotoApi();
        using var app = SignIn.App(auth, owner, new FakeDogApi(), photos: photos);
        using var browser = await SignIn.BrowserAsync(app, auth);

        var response = await BrowserForms.SubmitWithFileAsync(
            browser,
            "/profile",
            "save-owner",
            new Dictionary<string, string> { ["Name"] = "Ada Lovelace" },
            "Photo",
            new byte[(2 * 1024 * 1024) + 1]);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("larger than 2 MB", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        // 2 MB is not worth uploading only to be told 400, which a page cannot tell apart from a damaged file.
        Assert.Empty(photos.Uploads);
        Assert.Empty(photos.OwnerAttaches);
        Assert.Single(owner.Updates);
    }

    [Fact]
    public async Task AddingADog_WithAPhoto_AttachesItToTheDogTheApiJustCreated()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi { MineResult = new(AccountOutcomeStatus.Saved, FakeOwnerApi.Owner()) };
        var dogs = new FakeDogApi();
        var photos = new FakePhotoApi();
        using var app = SignIn.App(auth, owner, dogs, photos: photos);
        using var browser = await SignIn.BrowserAsync(app, auth);

        var response = await BrowserForms.SubmitWithFileAsync(
            browser,
            "/profile/dogs/new",
            "dog",
            new Dictionary<string, string> { ["Name"] = "Sky", ["Breed"] = "Labrador", ["Age"] = "4" },
            "Photo",
            FakePhotoApi.PngBytes());

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/profile", response.Headers.Location?.OriginalString);
        Assert.Single(dogs.Creates);

        // A new dog has no id until the API answers, so the attach can only be aimed at the id the create returned.
        var attach = Assert.Single(photos.DogAttaches);
        Assert.Equal(dogs.StoredId, attach.DogId);
        Assert.Equal(FakePhotoApi.UploadedId, attach.PhotoId);
    }

    [Fact]
    public async Task AddingADog_WithoutChoosingAPhoto_UploadsNothing()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi { MineResult = new(AccountOutcomeStatus.Saved, FakeOwnerApi.Owner()) };
        var dogs = new FakeDogApi();
        var photos = new FakePhotoApi();
        using var app = SignIn.App(auth, owner, dogs, photos: photos);
        using var browser = await SignIn.BrowserAsync(app, auth);

        // A browser posts an empty part for a file input nobody touched; that is "no photo", not a zero-byte upload.
        var response = await BrowserForms.SubmitWithFileAsync(
            browser,
            "/profile/dogs/new",
            "dog",
            new Dictionary<string, string> { ["Name"] = "Sky" },
            "Photo",
            []);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Single(dogs.Creates);
        Assert.Empty(photos.Uploads);
        Assert.Empty(photos.DogAttaches);
    }

    [Fact]
    public async Task ReplacingADogsPhoto_AttachesTheNewOneToThatDog()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi { MineResult = new(AccountOutcomeStatus.Saved, FakeOwnerApi.Owner()) };
        var dogs = new FakeDogApi { ProfilePhotoUrl = "https://api.test/old.png" };
        var photos = new FakePhotoApi();
        using var app = SignIn.App(auth, owner, dogs, photos: photos);
        using var browser = await SignIn.BrowserAsync(app, auth);

        var response = await BrowserForms.SubmitWithFileAsync(
            browser,
            $"/profile/dogs/{StoredDogId}",
            "dog",
            new Dictionary<string, string> { ["Name"] = "Sky", ["Age"] = "5" },
            "Photo",
            FakePhotoApi.PngBytes());

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Single(dogs.Updates);

        var attach = Assert.Single(photos.DogAttaches);
        Assert.Equal(StoredDogId, attach.DogId);
        Assert.Equal(FakePhotoApi.UploadedId, attach.PhotoId);
    }

    [Fact]
    public async Task RemovingADogsPhoto_IsASubmissionOfItsOwn_ThatDoesNotResaveTheDog()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi { MineResult = new(AccountOutcomeStatus.Saved, FakeOwnerApi.Owner()) };
        var dogs = new FakeDogApi { ProfilePhotoUrl = "https://api.test/old.png" };
        var photos = new FakePhotoApi();
        using var app = SignIn.App(auth, owner, dogs, photos: photos);
        using var browser = await SignIn.BrowserAsync(app, auth);

        var html = await browser.GetStringAsync($"/profile/dogs/{StoredDogId}");

        // Only offered when there is a photo, and posted to a form of its own.
        Assert.Contains("Remove photo", html, StringComparison.Ordinal);
        Assert.Contains("remove-dog-photo", html, StringComparison.Ordinal);
        // A POST of its own beside the details form: the framework adds the method and the hidden _handler that
        // routes this post to the remove handler, and neither exists until a page is served through an endpoint.
        Assert.Contains(
            "method=\"post\" class=\"flex flex-wrap items-center gap-4\"",
            html,
            StringComparison.Ordinal);
        Assert.Contains("value=\"remove-dog-photo\"", html, StringComparison.Ordinal);

        var response = await BrowserForms.SubmitAsync(
            browser,
            $"/profile/dogs/{StoredDogId}",
            "remove-dog-photo",
            new Dictionary<string, string>());

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal($"/profile/dogs/{StoredDogId}", response.Headers.Location?.OriginalString);
        Assert.Equal(StoredDogId, Assert.Single(photos.DogRemoves));

        // Removing the photo must not also save the details form beside it.
        Assert.Empty(dogs.Updates);
        Assert.Equal("Sky", dogs.Name);
    }

    [Fact]
    public async Task ADogWithoutAPhoto_IsNotOfferedTheRemoveButton()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi { MineResult = new(AccountOutcomeStatus.Saved, FakeOwnerApi.Owner()) };
        using var app = SignIn.App(auth, owner, new FakeDogApi());
        using var browser = await SignIn.BrowserAsync(app, auth);

        var html = await browser.GetStringAsync($"/profile/dogs/{StoredDogId}");

        Assert.DoesNotContain("remove-dog-photo", html, StringComparison.Ordinal);
        Assert.Contains("No photo", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RemovingTheOwnersPhoto_DoesNotTouchTheDetails()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi
        {
            MineResult = new(
                AccountOutcomeStatus.Saved,
                FakeOwnerApi.Owner(profilePhotoUrl: "https://api.test/owner.png"))
        };
        var photos = new FakePhotoApi();
        using var app = SignIn.App(auth, owner, new FakeDogApi(), photos: photos);
        using var browser = await SignIn.BrowserAsync(app, auth);

        var response = await BrowserForms.SubmitAsync(
            browser,
            "/profile",
            "remove-owner-photo",
            new Dictionary<string, string>());

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/profile", response.Headers.Location?.OriginalString);
        Assert.Equal(1, photos.OwnerRemoves);

        // The details form beside it posts Name, so a page that read the details out of this body would blank them.
        Assert.Empty(owner.Updates);
        Assert.Empty(owner.Creates);
    }

    [Fact]
    public async Task ABusinessProfile_UploadsThePhotoAndAttachesItToTheEstablishment()
    {
        var auth = new FakeAuthApi();
        var establishment = new FakeEstablishmentApi { MineResult = new(AccountOutcomeStatus.Saved, new()) };
        var photos = new FakePhotoApi();
        using var app = SignIn.App(auth, new FakeOwnerApi(), new FakeDogApi(), establishment, photos);
        using var browser =
            await SignIn.BrowserAsync(app, auth, UserRole.Establishment, "cafe@example.test");

        var response = await BrowserForms.SubmitWithFileAsync(
            browser,
            "/profile",
            "save-establishment",
            new Dictionary<string, string> { ["Name"] = "Barking Lot Café" },
            "Photo",
            FakePhotoApi.PngBytes());

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Single(establishment.Updates);
        Assert.Equal(FakePhotoApi.UploadedId, Assert.Single(photos.EstablishmentAttaches));
    }

    [Fact]
    public async Task APhotoServiceThatIsDown_StillSavesTheDetails()
    {
        var auth = new FakeAuthApi();
        var owner = new FakeOwnerApi { MineResult = new(AccountOutcomeStatus.Saved, FakeOwnerApi.Owner()) };
        var photos = new FakePhotoApi { Throws = new HttpRequestException("connection refused") };
        using var app = SignIn.App(auth, owner, new FakeDogApi(), photos: photos);
        using var browser = await SignIn.BrowserAsync(app, auth);

        var response = await BrowserForms.SubmitWithFileAsync(
            browser,
            "/profile",
            "save-owner",
            new Dictionary<string, string> { ["Name"] = "Ada Lovelace" },
            "Photo",
            FakePhotoApi.PngBytes());

        // The photo is the last thing that happens, so an unreachable photo service must not undo the save.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(
            "The photo service is unreachable right now.",
            await response.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);
        Assert.Single(owner.Updates);
    }
}
