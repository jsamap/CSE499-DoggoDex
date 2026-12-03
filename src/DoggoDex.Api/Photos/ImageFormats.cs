namespace DoggoDex.Api.Photos;

/// <summary>The image types this API understands. Anything else is refused, not guessed at.</summary>
public enum ImageFormat
{
    /// <summary>Not an image this API accepts: HTML, a PDF, a GIF, or a truncated file.</summary>
    Unknown,

    Jpeg,

    Png,

    /// <summary>
    /// A real WebP, recognised so the refusal can say so. Not accepted: EXIF/XMP live in RIFF chunks that would
    /// have to be removed and the container's size and VP8X flags rewritten, and this project has no decoder to
    /// prove the result still renders. Storing it unstripped is the one thing the design forbids, so it is refused.
    /// </summary>
    WebP
}

/// <summary>
/// Type detection by <b>magic bytes</b> — the first few bytes of the file itself.
/// </summary>
/// <remarks>
/// The client's <c>Content-Type</c> and its file name are ignored entirely: both are attacker-controlled, and a
/// file named <c>holiday.png</c> that is really an <c>image/svg+xml</c> or an HTML document would otherwise be
/// stored and later served under a type the browser would act on. What the bytes say is what is stored.
/// </remarks>
public static class ImageFormats
{
    public const string JpegContentType = "image/jpeg";
    public const string PngContentType = "image/png";

    /// <summary>The JPEG SOI marker plus the first byte of the following marker: <c>FF D8 FF</c>.</summary>
    private static ReadOnlySpan<byte> JpegMagic => [0xFF, 0xD8, 0xFF];

    /// <summary>The 8-byte PNG signature.</summary>
    private static ReadOnlySpan<byte> PngMagic => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static ImageFormat Detect(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 3 && data[..3].SequenceEqual(JpegMagic))
        {
            return ImageFormat.Jpeg;
        }

        if (data.Length >= 8 && data[..8].SequenceEqual(PngMagic))
        {
            return ImageFormat.Png;
        }

        // "RIFF" at 0 and "WEBP" at 8 — the other RIFF containers (WAV, AVI) start with different fourccs.
        if (data.Length >= 12
            && data[..4].SequenceEqual("RIFF"u8)
            && data.Slice(8, 4).SequenceEqual("WEBP"u8))
        {
            return ImageFormat.WebP;
        }

        return ImageFormat.Unknown;
    }

    /// <summary>The content type to store and to answer <c>GET api/photos/{id}</c> with.</summary>
    public static string? ContentType(ImageFormat format) => format switch
    {
        ImageFormat.Jpeg => JpegContentType,
        ImageFormat.Png => PngContentType,
        _ => null
    };
}
