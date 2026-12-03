using DoggoDex.Web.Photos;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace DoggoDex.Web.Tests.Photos;

/// <summary>
/// Reading a posted editor form: which form posted, and whether it carried a photo. Both questions exist because
/// the site renders statically and the editors have two forms that post to the same component.
/// </summary>
public class PhotoFormTests
{
    [Fact]
    public void TheDetailsForm_IsTheOneThatCarriesAName()
    {
        Assert.True(PhotoForm.CarriesDetails(Form(("Name", "Sky"))));
    }

    [Fact]
    public void ARemoveForm_CarriesNoDetails()
    {
        // "Remove the photo" and "remove this dog" post the antiforgery token and the handler, nothing else. A page
        // that read Name out of this body would blank the form it is meant to leave alone.
        Assert.False(PhotoForm.CarriesDetails(Form()));
        Assert.False(PhotoForm.CarriesDetails(Form(("_handler", "remove-dog"))));
    }

    [Fact]
    public void TheFileInput_IsReadFromItsField()
    {
        var file = File(length: 16);

        var form = Form(files: [file]);

        Assert.Same(file, PhotoForm.ChosenFile(form));
    }

    [Fact]
    public void AnUntouchedInput_IsNoFile()
    {
        // A browser posts an empty part for a file input nobody touched, so "no photo" arrives as zero bytes rather
        // than as a missing field. Uploading it would be a 400 from the API for a form that was simply left alone.
        var form = Form(files: [File(length: 0)]);

        Assert.Null(PhotoForm.ChosenFile(form));
    }

    [Fact]
    public void AFormWithNoFileAtAll_IsNoFile()
    {
        Assert.Null(PhotoForm.ChosenFile(Form(("Name", "Sky"))));
    }

    [Fact]
    public void AFileUnderAnotherName_IsIgnored()
    {
        var form = Form(files: [File(field: "SomethingElse")]);

        Assert.Null(PhotoForm.ChosenFile(form));
    }

    private static IFormFile File(int length = 16, string field = PhotoUploads.FieldName) =>
        new FormFile(new MemoryStream(new byte[length]), 0, length, field, "photo.png");

    private static IFormCollection Form(
        params (string Key, string? Value)[] fields) =>
        Form(fields, files: []);

    private static IFormCollection Form(
        (string Key, string? Value)[]? fields = null,
        IFormFile[]? files = null)
    {
        // FormFileCollection only collects through Add, so the files go in one at a time.
        var collection = new FormFileCollection();
        foreach (var file in files ?? [])
        {
            collection.Add(file);
        }

        return new FormCollection(
            (fields ?? []).ToDictionary(field => field.Key, field => new StringValues(field.Value)),
            collection);
    }
}
