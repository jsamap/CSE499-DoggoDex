using System.Net;
using System.Net.Http.Json;
using DoggoDex.Api.Controllers;
using DoggoDex.Api.Infrastructure;
using DoggoDex.Api.Models;
using DoggoDex.Shared.Establishments;
using DoggoDex.Shared.Models;
using DoggoDex.Shared.Photos;
using DoggoDex.Shared.Profiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;


namespace DoggoDex.Tests.Integration;

/// <summary>
/// The photo endpoints (DOG-15): what may be uploaded, what is stripped out of it, who may attach it to which
/// profile, and what the browser gets back when it asks for the bytes.
/// </summary>
/// <remarks>
/// The interesting assertions here are the negative ones — a spoofed content type, a WebP, a photo belonging to
/// another account — because the happy path is the part a page exercises anyway. The bytes are real images, so a
/// "the picture survived the metadata strip" assertion means the exact file that went in came back out.
/// </remarks>
[Collection(ApiCollection.Name)]
public class PhotosApiTests(ApiFactory factory)
{
    [Fact]
    public async Task Upload_AcceptsAJpeg_AndServesItAnonymouslyWithCacheHeaders()
    {
        if (!ApiFactory.HasDatabase)
        {
            return; // Requires Postgres; skipped without ConnectionStrings__DefaultConnection.
        }

        var (client, _) = await factory.RegisterAsync(UserRole.Owner);

        var photo = await UploadAsync(client, PhotoFixtures.Jpeg);

        Assert.StartsWith("http://localhost/api/photos/", photo.Url, StringComparison.Ordinal);

        // A browser loading <img src> sends no bearer token, so the bytes have to be anonymous.
        using var anonymous = factory.CreateClient();
        using var response = await anonymous.GetAsync(photo.Url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/jpeg", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("cross-origin", response.Headers.GetValues("Cross-Origin-Resource-Policy").Single());
        Assert.Equal("public, max-age=86400", response.Headers.CacheControl?.ToString());
        Assert.NotNull(response.Headers.ETag);

        Assert.Equal(PhotoFixtures.Jpeg, await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Get_AnswersNotModified_WhenTheEtagIsPresented()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (client, _) = await factory.RegisterAsync(UserRole.Owner);
        var photo = await UploadAsync(client, PhotoFixtures.Jpeg);

        using var anonymous = factory.CreateClient();
        using var first = await anonymous.GetAsync(photo.Url);

        var request = new HttpRequestMessage(HttpMethod.Get, photo.Url);
        request.Headers.TryAddWithoutValidation("If-None-Match", first.Headers.ETag!.ToString());

        using var second = await anonymous.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotModified, second.StatusCode);
        Assert.Equal("cross-origin", second.Headers.GetValues("Cross-Origin-Resource-Policy").Single());
        Assert.Empty(await second.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task AGpsExifJpeg_LosesItsMetadata_AndThePictureIsUnchanged()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (client, _) = await factory.RegisterAsync(UserRole.Owner);

        var withGps = PhotoFixtures.JpegWithGpsExif();

        // The fixture really does carry something to remove: an APP1 segment with the "Exif" signature in it.
        Assert.True(withGps.Length > PhotoFixtures.Jpeg.Length);
        Assert.Contains("Exif", System.Text.Encoding.ASCII.GetString(withGps), StringComparison.Ordinal);

        var photo = await UploadAsync(client, withGps);

        using var anonymous = factory.CreateClient();
        var stored = await anonymous.GetByteArrayAsync(photo.Url);

        // Byte for byte the original picture: every EXIF/GPS byte is gone and nothing else was re-encoded.
        Assert.Equal(PhotoFixtures.Jpeg, stored);
        Assert.DoesNotContain("Exif", System.Text.Encoding.ASCII.GetString(stored), StringComparison.Ordinal);
    }

    [Fact]
    public async Task APngTextChunk_LosesItsText_AndThePictureIsUnchanged()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (client, _) = await factory.RegisterAsync(UserRole.Owner);

        var withText = PhotoFixtures.PngWithText();
        Assert.Contains("Zed-phone", System.Text.Encoding.ASCII.GetString(withText), StringComparison.Ordinal);

        var photo = await UploadAsync(client, withText, "photo.png", "image/png");

        using var anonymous = factory.CreateClient();
        var stored = await anonymous.GetByteArrayAsync(photo.Url);

        Assert.Equal(PhotoFixtures.Png, stored);
        Assert.DoesNotContain("Zed-phone", System.Text.Encoding.ASCII.GetString(stored), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASpoofedContentType_IsStoredAsWhatTheBytesActuallyAre()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (client, _) = await factory.RegisterAsync(UserRole.Owner);

        // PNG bytes, a .jpg name, and a content type of image/jpeg: only the bytes are believed.
        var photo = await UploadAsync(client, PhotoFixtures.Png, "holiday.jpg", "image/jpeg");

        using var anonymous = factory.CreateClient();
        using var response = await anonymous.GetAsync(photo.Url);

        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task ANonImage_IsRefused()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (client, _) = await factory.RegisterAsync(UserRole.Owner);

        using var response = await PhotoFixtures.UploadAsync(client, PhotoFixtures.Gif, "photo.gif", "image/gif");

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
    }

    [Fact]
    public async Task WebP_IsRefused_WithAReasonThatSaysWhy()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (client, _) = await factory.RegisterAsync(UserRole.Owner);

        using var response = await PhotoFixtures.UploadAsync(client, PhotoFixtures.WebP, "photo.webp", "image/webp");

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Assert.Contains("WebP", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnEmptyUpload_IsRefused()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (client, _) = await factory.RegisterAsync(UserRole.Owner);

        using var response = await PhotoFixtures.UploadAsync(client, [], "empty.jpg", "image/jpeg");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task AnOversizedUpload_IsRefused()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (client, _) = await factory.RegisterAsync(UserRole.Owner);

        // A real JPEG with a megabyte of padding appended: the type check would pass, the size check must not.
        var oversized = new byte[PhotosController.MaxBytes + 1];
        PhotoFixtures.Jpeg.CopyTo(oversized, 0);

        using var response = await PhotoFixtures.UploadAsync(client, oversized);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("2 MB", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheEleventhPhotoForOneAccount_IsRefused()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (client, _) = await factory.RegisterAsync(UserRole.Owner);

        for (var i = 0; i < PhotosController.MaxPhotosPerUser; i++)
        {
            await UploadAsync(client, PhotoFixtures.Jpeg);
        }

        using var response = await PhotoFixtures.UploadAsync(client, PhotoFixtures.Jpeg);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("up to 10 photos", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASignedOutCaller_CannotUploadOrAttach()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        using var anonymous = factory.CreateClient();

        using var upload = await PhotoFixtures.UploadAsync(anonymous, PhotoFixtures.Jpeg);
        Assert.Equal(HttpStatusCode.Unauthorized, upload.StatusCode);

        using var attach = await anonymous.PutAsJsonAsync(
            "/api/photos/attach/owner",
            new AttachPhotoRequest { PhotoId = Guid.NewGuid() });

        Assert.Equal(HttpStatusCode.Unauthorized, attach.StatusCode);
    }

    // --- attach, ownership, replacement -------------------------------------------------------------------

    [Fact]
    public async Task AnOwnerCanAttachAPhoto_AndReplacingItDeletesTheOldBytes()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (client, _) = await factory.RegisterAsync(UserRole.Owner);
        await CreateOwnerProfileAsync(client);

        var first = await UploadAsync(client, PhotoFixtures.Jpeg);
        Assert.Equal(HttpStatusCode.NoContent, (await AttachToOwnerAsync(client, first.Id)).StatusCode);

        var after = await client.GetFromJsonAsync<OwnerResponse>("/api/owners/me");
        Assert.Equal(first.Url, after!.ProfilePhotoUrl);

        var second = await UploadAsync(client, PhotoFixtures.Png, "photo.png", "image/png");
        Assert.Equal(HttpStatusCode.NoContent, (await AttachToOwnerAsync(client, second.Id)).StatusCode);

        using var anonymous = factory.CreateClient();

        // The replaced photo is deleted, not merely unreferenced: the ten-photo budget is for photos that exist,
        // and an orphaned 2 MB row is a leak.
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync(first.Url)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync(second.Url)).StatusCode);

        var replaced = await client.GetFromJsonAsync<OwnerResponse>("/api/owners/me");
        Assert.Equal(second.Url, replaced!.ProfilePhotoUrl);
    }

    [Fact]
    public async Task RemovingThePhoto_ClearsTheUrlAndDeletesTheBytes()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (client, _) = await factory.RegisterAsync(UserRole.Owner);
        await CreateOwnerProfileAsync(client);

        var photo = await UploadAsync(client, PhotoFixtures.Jpeg);
        await AttachToOwnerAsync(client, photo.Id);

        using var removed = await client.DeleteAsync("/api/photos/attach/owner");
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);

        var owner = await client.GetFromJsonAsync<OwnerResponse>("/api/owners/me");
        Assert.Null(owner!.ProfilePhotoUrl);

        using var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync(photo.Url)).StatusCode);
    }

    [Fact]
    public async Task AnotherAccountsPhoto_CannotBeAttached()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (owner, _) = await factory.RegisterAsync(UserRole.Owner);
        await CreateOwnerProfileAsync(owner);
        var photo = await UploadAsync(owner, PhotoFixtures.Jpeg);

        var (stranger, _) = await factory.RegisterAsync(UserRole.Owner);
        await CreateOwnerProfileAsync(stranger);

        using var response = await AttachToOwnerAsync(stranger, photo.Id);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task AnotherOwnersDog_CannotBeDecorated()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (owner, _) = await factory.RegisterAsync(UserRole.Owner);
        await CreateOwnerProfileAsync(owner);

        using var created = await owner.PostAsJsonAsync("/api/dogs", new DogUpsertRequest { Name = "Sky" });
        created.EnsureSuccessStatusCode();
        var dog = (await created.Content.ReadFromJsonAsync<DogResponse>())!;

        var (stranger, _) = await factory.RegisterAsync(UserRole.Owner);
        await CreateOwnerProfileAsync(stranger);
        var strangerPhoto = await UploadAsync(stranger, PhotoFixtures.Jpeg);

        using var refused = await stranger.PutAsJsonAsync(
            $"/api/photos/attach/dog/{dog.Id}",
            new AttachPhotoRequest { PhotoId = strangerPhoto.Id });

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);

        // The owner may do it — the refusal above is about ownership, not about a broken endpoint.
        var ownPhoto = await UploadAsync(owner, PhotoFixtures.Jpeg);
        using var attached = await owner.PutAsJsonAsync(
            $"/api/photos/attach/dog/{dog.Id}",
            new AttachPhotoRequest { PhotoId = ownPhoto.Id });

        Assert.Equal(HttpStatusCode.NoContent, attached.StatusCode);

        var updated = await owner.GetFromJsonAsync<DogResponse>($"/api/dogs/{dog.Id}");
        Assert.Equal(ownPhoto.Url, updated!.ProfilePhotoUrl);
    }

    [Theory]
    [InlineData(UserRole.Community)]
    [InlineData(UserRole.Establishment)]
    public async Task TheWrongRole_CannotDecorateAnOwnerProfile(UserRole role)
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (client, _) = await factory.RegisterAsync(role);

        // Uploading is allowed for any signed-in account; attaching to an owner profile is not.
        var photo = await UploadAsync(client, PhotoFixtures.Jpeg);

        using var response = await AttachToOwnerAsync(client, photo.Id);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task AnEstablishmentCannotStoreAForeignPhotoUrl()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (client, _) = await factory.RegisterAsync(UserRole.Establishment);

        using var foreign = await client.PostAsJsonAsync("/api/establishments", new EstablishmentUpsertRequest
        {
            Name = "The Copper Kettle",
            ProfilePhotoUrl = "https://images.example.com/copper-kettle.png"
        });

        Assert.Equal(HttpStatusCode.BadRequest, foreign.StatusCode);
        Assert.Contains("ProfilePhotoUrl", await foreign.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        // A photo this API stored is accepted.
        var photo = await UploadAsync(client, PhotoFixtures.Jpeg);

        using var created = await client.PostAsJsonAsync("/api/establishments", new EstablishmentUpsertRequest
        {
            Name = "The Copper Kettle",
            ProfilePhotoUrl = photo.Url
        });

        created.EnsureSuccessStatusCode();

        using var attached = await client.PutAsJsonAsync(
            "/api/photos/attach/establishment",
            new AttachPhotoRequest { PhotoId = photo.Id });

        Assert.Equal(HttpStatusCode.NoContent, attached.StatusCode);

        var establishment = await client.GetFromJsonAsync<EstablishmentResponse>("/api/establishments/me");
        Assert.Equal(photo.Url, establishment!.ProfilePhotoUrl);
    }

    [Fact]
    public async Task AnEstablishmentMaySaveItsDetails_WhileReSendingThePhotoUrlItAlreadyStored()
    {
        if (!ApiFactory.HasDatabase)
        {
            return;
        }

        var (client, _) = await factory.RegisterAsync(UserRole.Establishment);
        var name = $"The Copper Kettle {Guid.NewGuid():N}";

        using var created = await client.PostAsJsonAsync("/api/establishments", new EstablishmentUpsertRequest
        {
            Name = name,
            PetPolicy = "Dogs welcome on the terrace."
        });

        created.EnsureSuccessStatusCode();

        // A profile written before "a business photo must be one this site stored" landed. No endpoint can create
        // one now, so it is set where the rule cannot reach it — the row — which is exactly how the seeded demo
        // business got its Unsplash URL.
        const string legacy = "https://images.unsplash.com/photo-1554118811-1e0d58224f24";

        await WithEstablishmentAsync(name, row =>
        {
            row.ProfilePhotoUrl = legacy;
            return Task.CompletedTask;
        });

        // What the editor posts when the visitor edits the pet policy and leaves the photo alone: the profile it
        // loaded, photo URL and all. This used to 400 on a field the form no longer shows.
        using var edited = await client.PutAsJsonAsync("/api/establishments/me", new EstablishmentUpsertRequest
        {
            Name = name,
            PetPolicy = "Dogs welcome on the terrace, water bowls at the counter.",
            ProfilePhotoUrl = legacy
        });

        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);

        var saved = await client.GetFromJsonAsync<EstablishmentResponse>("/api/establishments/me");
        Assert.Equal("Dogs welcome on the terrace, water bowls at the counter.", saved!.PetPolicy);
        Assert.Equal(legacy, saved.ProfilePhotoUrl);

        // The exemption is "unchanged", not "anything goes": a new foreign origin is still refused.
        using var foreign = await client.PutAsJsonAsync("/api/establishments/me", new EstablishmentUpsertRequest
        {
            Name = name,
            ProfilePhotoUrl = "https://images.example.com/swapped-in.png"
        });

        Assert.Equal(HttpStatusCode.BadRequest, foreign.StatusCode);
        Assert.Contains(
            "ProfilePhotoUrl",
            await foreign.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);
    }

    /// <summary>
    /// Changes one establishment straight in the database, which is the only way to reach a state no endpoint
    /// will create — a <c>ProfilePhotoUrl</c> from another host.
    /// </summary>
    private async Task WithEstablishmentAsync(string name, Func<Establishment, Task> change)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var row = await db.Establishments.SingleAsync(e => e.Name == name);
        await change(row);
        await db.SaveChangesAsync();
    }

    private static Task<HttpResponseMessage> AttachToOwnerAsync(HttpClient client, Guid photoId) =>
        client.PutAsJsonAsync("/api/photos/attach/owner", new AttachPhotoRequest { PhotoId = photoId });

    private static async Task CreateOwnerProfileAsync(HttpClient client)
    {
        using var response = await client.PostAsJsonAsync("/api/owners", new OwnerUpsertRequest
        {
            Name = $"Owner {Guid.NewGuid():N}"
        });

        response.EnsureSuccessStatusCode();
    }

    private static async Task<PhotoResponse> UploadAsync(
        HttpClient client,
        byte[] bytes,
        string fileName = "photo.jpg",
        string contentType = "image/jpeg")
    {
        using var response = await PhotoFixtures.UploadAsync(client, bytes, fileName, contentType);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var photo = await response.Content.ReadFromJsonAsync<PhotoResponse>();

        Assert.NotNull(photo);

        return photo!;
    }
}
