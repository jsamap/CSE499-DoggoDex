namespace DoggoDex.Web.Photos;

/// <summary>
/// Reading a posted photo form: whether it is the details form that posted, and which file came with it.
/// </summary>
/// <remarks>
/// The site renders statically, so a page reads its own form body by hand (see Components/Pages/Login.razor).
/// Photos add the one wrinkle worth naming: an editor now has two forms — save the details, and remove the photo —
/// and both post to the same component. Only the save form carries the text fields, so a page that read them out of
/// a removal post would blank the form it is meant to preserve.
/// </remarks>
public static class PhotoForm
{
    /// <summary>
    /// Whether this post came from the details form rather than from one of the photo forms beside it.
    /// </summary>
    /// <remarks>
    /// The details form is the only one that posts <c>Name</c>: it is required on all three editors (owner, dog,
    /// business), while "remove the photo" and "remove this dog" post nothing but the antiforgery token. Asking the
    /// body beats asking the framework's hidden <c>_handler</c> field, whose value need not equal the
    /// <c>FormName</c> and would make <c>dog</c> match <c>remove-dog</c>.
    /// </remarks>
    public static bool CarriesDetails(IFormCollection form) => form.ContainsKey("Name");

    /// <summary>
    /// The file the visitor chose, or <c>null</c> when the input was left alone. A browser posts an empty part for an
    /// untouched file input, and that part arrives with a length of zero, so "no photo" is a file of no bytes rather
    /// than a missing field.
    /// </summary>
    public static IFormFile? ChosenFile(IFormCollection form, string field = PhotoUploads.FieldName)
    {
        var file = form.Files.GetFile(field);

        return file is null || file.Length == 0 ? null : file;
    }
}
