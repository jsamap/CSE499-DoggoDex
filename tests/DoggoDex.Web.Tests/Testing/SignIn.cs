using System.Net;
using DoggoDex.Shared.Models;
using DoggoDex.Web.Api;
using Microsoft.Extensions.DependencyInjection;

namespace DoggoDex.Web.Tests.Testing;

/// <summary>
/// Signs a browser in through the real form, so everything after it works against a real auth cookie rather
/// than a stubbed identity. The API answers are fakes, the cookie is not.
/// </summary>
internal static class SignIn
{
    /// <summary>
    /// Adds the fakes an account-page test needs and returns the app plus a browser that is already signed in
    /// as <paramref name="role"/>. <paramref name="userId"/> is the account's id, for a page that has to
    /// recognise the rows it owns.
    /// </summary>
    public static async Task<HttpClient> BrowserAsync(
        WebApp app,
        FakeAuthApi auth,
        UserRole role = UserRole.Owner,
        string email = "owner@example.test",
        Guid? userId = null)
    {
        auth.LoginResult = FakeAuthApi.SignedIn(DateTimeOffset.UtcNow.AddHours(1), role, email, userId);

        var browser = app.CreateBrowser();

        var response = await BrowserForms.SubmitAsync(
            browser,
            "/login",
            "sign-in",
            new Dictionary<string, string>
            {
                ["Email"] = email,
                ["Password"] = "password1"
            });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        return browser;
    }

    /// <summary>
    /// The fakes an account-page test needs, registered over the real clients. The establishment client is
    /// included because /profile and /establishments/{id} both ask it something — even an Owner account's page
    /// must not reach for it, and registering it is what makes that assertable.
    /// </summary>
    public static WebApp App(
        FakeAuthApi auth,
        FakeOwnerApi owner,
        FakeDogApi dogs,
        FakeEstablishmentApi? establishments = null,
        FakePhotoApi? photos = null) =>
        new(services =>
        {
            services.AddSingleton<IAuthApi>(auth);
            services.AddSingleton<IOwnerApi>(owner);
            services.AddSingleton<IDogApi>(dogs);
            services.AddSingleton<IEstablishmentApi>(establishments ?? new FakeEstablishmentApi());
            services.AddSingleton<IPhotoApi>(photos ?? new FakePhotoApi());
        });
}
