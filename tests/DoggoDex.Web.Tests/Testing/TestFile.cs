using Microsoft.AspNetCore.Http;

namespace DoggoDex.Web.Tests.Testing;

/// <summary>
/// An <see cref="IFormFile"/> a test can build in one line, content type included. <see cref="FormFile"/> takes a
/// stream and derives its content type from part headers a hand-built file does not have, which leaves it null —
/// itself a case worth testing, but not the one most tests mean.
/// </summary>
internal sealed class TestFile(
    byte[] bytes,
    string name = "Photo",
    string fileName = "photo.png",
    string contentType = "image/png") : IFormFile
{
    public string ContentType { get; } = contentType;

    public string ContentDisposition => $"form-data; name=\"{Name}\"; filename=\"{FileName}\"";

    public IHeaderDictionary Headers { get; } = new HeaderDictionary();

    public long Length => bytes.Length;

    public string Name { get; } = name;

    public string FileName { get; } = fileName;

    public Stream OpenReadStream() => new MemoryStream(bytes);

    public void CopyTo(Stream target) => OpenReadStream().CopyTo(target);

    public Task CopyToAsync(Stream target, CancellationToken cancellationToken = default) =>
        OpenReadStream().CopyToAsync(target, cancellationToken);
}
