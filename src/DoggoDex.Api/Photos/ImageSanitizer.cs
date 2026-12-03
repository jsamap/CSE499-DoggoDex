using System.Text;

namespace DoggoDex.Api.Photos;

/// <summary>
/// Removes metadata from an image before it is stored — with our own parsing, no image library.
/// </summary>
/// <remarks>
/// <para>
/// A phone photo carries more than pixels: EXIF holds GPS coordinates, the device serial number and the time it
/// was taken, XMP can hold the editor's history, and PNG text chunks can hold anything a tool chose to write.
/// Publishing a profile photo should not publish where its owner lives, so the segments below are dropped:
/// </para>
/// <list type="bullet">
/// <item>JPEG: <c>APP1</c> (<c>FFE1</c> — Exif and XMP) and <c>APP13</c> (<c>FFED</c> — Photoshop IRB, which is
/// where IPTC captions and keywords live). Everything else, including the JFIF <c>APP0</c> header and the
/// entropy-coded scan data, is copied through byte for byte, so the picture itself is untouched.</item>
/// <item>PNG: the <c>eXIf</c>, <c>tEXt</c>, <c>zTXt</c> and <c>iTXt</c> chunks. Every other chunk — including
/// <c>IHDR</c>, <c>IDAT</c> and <c>IEND</c> — is copied verbatim with its CRC intact, because nothing inside a
/// kept chunk is modified.</item>
/// </list>
/// <para>
/// Nothing is re-encoded, so there is no quality loss and no decoder to trust. A file whose structure does not
/// parse returns <c>null</c> and is refused by the caller: an image this code cannot walk is an image whose
/// metadata it cannot promise to have removed.
/// </para>
/// </remarks>
public static class ImageSanitizer
{
    // JPEG markers.
    private const byte MarkerStart = 0xFF;
    private const byte App1 = 0xE1;
    private const byte App13 = 0xED;
    private const byte Sos = 0xDA;
    private const byte Eoi = 0xD9;

    /// <summary>
    /// <paramref name="data"/> with its metadata segments removed, or null when the file's structure cannot be
    /// parsed (in which case nothing about its metadata can be promised, so it must not be stored).
    /// </summary>
    public static byte[]? Strip(byte[] data, ImageFormat format) => format switch
    {
        ImageFormat.Jpeg => StripJpeg(data),
        ImageFormat.Png => StripPng(data),
        _ => null
    };

    /// <summary>
    /// Walks the JPEG's marker segments and drops APP1/APP13. At SOS the compressed data begins and is copied
    /// without inspection: it contains no metadata, and 0xFF bytes inside it are escaped, so parsing further
    /// would mean implementing an entropy decoder for no benefit.
    /// </summary>
    private static byte[]? StripJpeg(byte[] data)
    {
        // SOI, then segments. Anything shorter than an SOI plus an EOI is not a JPEG.
        if (data.Length < 4 || data[0] != MarkerStart || data[1] != 0xD8)
        {
            return null;
        }

        using var output = new MemoryStream(data.Length);
        output.Write(data, 0, 2);

        var offset = 2;

        while (offset < data.Length)
        {
            if (data[offset] != MarkerStart)
            {
                // A segment must begin with 0xFF; anything else means the file is not laid out as claimed.
                return null;
            }

            var markerStart = offset;

            // Fill bytes: one 0xFF introduces a marker, but the specification permits padding 0xFFs before it.
            while (offset < data.Length && data[offset] == MarkerStart)
            {
                offset++;
            }

            if (offset >= data.Length)
            {
                return null;
            }

            var marker = data[offset];
            offset++;

            // Standalone markers with no length field.
            if (marker == 0xD8 || marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7))
            {
                output.Write(data, markerStart, offset - markerStart);
                continue;
            }

            // Inside the scan, or the end of the image: copy the rest untouched.
            if (marker == Sos || marker == Eoi)
            {
                output.Write(data, markerStart, data.Length - markerStart);
                return output.ToArray();
            }

            if (offset + 2 > data.Length)
            {
                return null;
            }

            // The length field counts itself but not the 0xFF and the marker byte.
            var length = (data[offset] << 8) | data[offset + 1];

            if (length < 2 || offset + length > data.Length)
            {
                return null;
            }

            var segmentEnd = offset + length;

            if (marker != App1 && marker != App13)
            {
                output.Write(data, markerStart, segmentEnd - markerStart);
            }

            offset = segmentEnd;
        }

        // Falling off the end means the file never reached its scan data or its EOI: truncated, so refused.
        return null;
    }

    /// <summary>Drops the PNG chunks that can carry text or EXIF; keeps every other chunk byte for byte.</summary>
    private static byte[]? StripPng(byte[] data)
    {
        // Signature plus at least one chunk header and its CRC.
        if (data.Length < 8 + 12)
        {
            return null;
        }

        using var output = new MemoryStream(data.Length);
        output.Write(data, 0, 8);

        var offset = 8;

        while (offset + 12 <= data.Length)
        {
            var length = ReadBigEndianInt32(data, offset);

            // The chunk must fit, and a length can never be negative (the top bit of a 31-bit field).
            if (length < 0 || length > data.Length - offset - 12)
            {
                return null;
            }

            var type = Encoding.ASCII.GetString(data, offset + 4, 4);
            var total = length + 12;

            if (!IsStrippedChunk(type))
            {
                output.Write(data, offset, total);
            }

            offset += total;

            if (type == "IEND")
            {
                // Nothing is valid after IEND; anything appended there is dropped rather than copied.
                return output.ToArray();
            }
        }

        // No IEND: truncated.
        return null;
    }

    /// <summary>The four chunk types that can describe the image's author rather than the image.</summary>
    private static bool IsStrippedChunk(string type) => type is "eXIf" or "tEXt" or "zTXt" or "iTXt";

    private static int ReadBigEndianInt32(byte[] data, int offset) =>
        (data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3];
}
