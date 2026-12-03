using System.Net.Http.Headers;
using System.Text;

namespace DoggoDex.Tests.Integration;

/// <summary>
/// Real image bytes for the photo tests, built so the tests say what they mean: a genuine 4×4 JPEG and PNG
/// (both produced by a normal encoder, kept here as base64), and two helpers that add the metadata the API is
/// supposed to remove — a GPS EXIF block in the JPEG and a text chunk in the PNG.
/// </summary>
/// <remarks>
/// The base images are real files rather than made-up bytes, so "the picture is still valid afterwards" means
/// something: the sanitizer hands back exactly these bytes once the added segment is gone, and nothing else about
/// the image changes.
/// </remarks>
internal static class PhotoFixtures
{
    /// <summary>A 4x4 JPEG, 633 bytes, with nothing in it but its JFIF header.</summary>
    public static byte[] Jpeg { get; } = Convert.FromBase64String(
"/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAYEBQYFBAYGBQYHBwYIChAKCgkJChQODwwQFxQYGBcUFhYaHSUfGhsj"
        + "HBYWICwgIyYnKSopGR8tMC0oMCUoKSj/2wBDAQcHBwoIChMKChMoGhYaKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgo"
        + "KCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCj/wAARCAAEAAQDASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAA"
        + "AAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAk"
        + "M2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKT"
        + "lJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QA"
        + "HwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdh"
        + "cRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hp"
        + "anN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk"
        + "5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwDgKKKK+eP2E//Z");

    /// <summary>A 4×4 PNG, 77 bytes: signature, IHDR, IDAT, IEND.</summary>
    public static byte[] Png { get; } = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAQAAAAECAIAAAAmkwkpAAAAFElEQVR4nGM8ISfHAANMDEgANwcANHYBDK9qubUAAAAASUVORK5CYII=");

    /// <summary>What a GIF starts with — an image type this API does not accept.</summary>
    public static byte[] Gif { get; } = Encoding.ASCII.GetBytes("GIF89a\u0001\u0000\u0001\u0000\u0000\u0000\u0000;");

    /// <summary>A RIFF container declaring itself WebP, enough for the type check to recognise and refuse it.</summary>
    public static byte[] WebP { get; } =
    [
        (byte)'R', (byte)'I', (byte)'F', (byte)'F', 4, 0, 0, 0,
        (byte)'W', (byte)'E', (byte)'B', (byte)'P',
        (byte)'V', (byte)'P', (byte)'8', (byte)' '
    ];

    /// <summary>
    /// <see cref="Jpeg"/> with an APP1 EXIF segment carrying a GPS IFD (a latitude reference), inserted directly
    /// after the SOI exactly where a camera writes it.
    /// </summary>
    public static byte[] JpegWithGpsExif()
    {
        // TIFF header (little endian) + IFD0 with one entry pointing at the GPS IFD at offset 26 + that IFD.
        byte[] tiff =
        [
            0x49, 0x49, 0x2A, 0x00,                                           // "II", 42
            0x08, 0x00, 0x00, 0x00,                                           // IFD0 at offset 8
            0x01, 0x00,                                                       // one entry
            0x25, 0x88, 0x04, 0x00, 0x01, 0x00, 0x00, 0x00, 0x1A, 0x00, 0x00, 0x00, // GPSInfoIFDPointer -> 26
            0x00, 0x00, 0x00, 0x00,                                           // no next IFD
            0x01, 0x00,                                                       // GPS IFD: one entry
            0x01, 0x00, 0x02, 0x00, 0x02, 0x00, 0x00, 0x00, 0x4E, 0x00, 0x00, 0x00, // GPSLatitudeRef = "N"
            0x00, 0x00, 0x00, 0x00                                            // no next IFD
        ];

        // "Exif\0\0" + TIFF; the segment length counts those two bytes but not the marker itself.
        var payload = new List<byte> { (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0 };
        payload.AddRange(tiff);

        var segmentLength = payload.Count + 2;

        var output = new List<byte> { 0xFF, 0xD8, 0xFF, 0xE1, (byte)(segmentLength >> 8), (byte)segmentLength };
        output.AddRange(payload);
        output.AddRange(Jpeg[2..]);   // everything after the SOI: the rest of a valid JPEG

        return [.. output];
    }

    /// <summary><see cref="Png"/> with a <c>tEXt</c> chunk (an author note) inserted after IHDR.</summary>
    public static byte[] PngWithText()
    {
        var text = Encoding.ASCII.GetBytes("Author\0Zed-phone 52.52N 13.40E");
        var typeAndData = new byte[4 + text.Length];
        Encoding.ASCII.GetBytes("tEXt").CopyTo(typeAndData, 0);
        text.CopyTo(typeAndData, 4);

        var chunk = new List<byte>();
        chunk.AddRange(BigEndian(text.Length));
        chunk.AddRange(typeAndData);
        chunk.AddRange(BigEndian((int)Crc32(typeAndData)));

        // After the 8-byte signature and the 25-byte IHDR chunk (length, type, 13 bytes of data, CRC).
        var output = new List<byte>();
        output.AddRange(Png[..33]);
        output.AddRange(chunk);
        output.AddRange(Png[33..]);

        return [.. output];
    }

    /// <summary>Posts <paramref name="bytes"/> as the <c>file</c> field, with the given name and claimed type.</summary>
    public static async Task<HttpResponseMessage> UploadAsync(
        HttpClient client,
        byte[] bytes,
        string fileName = "photo.jpg",
        string contentType = "image/jpeg")
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(file, "file", fileName);

        return await client.PostAsync("/api/photos", form);
    }

    private static byte[] BigEndian(int value) =>
        [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];

    /// <summary>The CRC-32 every PNG chunk carries (polynomial 0xEDB88320, as the specification defines it).</summary>
    private static uint Crc32(ReadOnlySpan<byte> bytes)
    {
        var crc = 0xFFFFFFFFu;

        foreach (var value in bytes)
        {
            crc ^= value;

            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return crc ^ 0xFFFFFFFFu;
    }
}
