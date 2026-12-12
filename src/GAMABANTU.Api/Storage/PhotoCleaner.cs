using System.Buffers.Binary;

namespace GAMABANTU.Api.Storage;

/// <summary>
/// Takes everything out of a photo that isn't the picture: GPS location, phone model, dates, comments and hidden thumbnails.
/// The picture itself isn't touched, so it loses no quality. Null when the file is broken.
/// </summary>
public static class PhotoCleaner
{
    public static byte[]? Clean(byte[] image, string extension) => extension switch
    {
        "jpg" => Jpeg(image),
        "png" => Png(image),
        "webp" => WebP(image),
        _ => null,
    };

    private static byte[]? Jpeg(ReadOnlySpan<byte> b)
    {
        using var clean = new MemoryStream(b.Length);
        clean.Write(b[..2]);
        var picture = false;
        for (var i = 2; ;)
        {
            while (i + 1 < b.Length && b[i] == 0xFF && b[i + 1] == 0xFF) i++; // Padding.
            if (i + 1 >= b.Length || b[i] != 0xFF) return null;
            var kind = b[i + 1];
            if (kind == 0xD9) break; // Phones hide a second photo behind the end. It stays out.
            if (i + 4 > b.Length) return null;
            var length = 2 + BinaryPrimitives.ReadUInt16BigEndian(b[(i + 2)..]);
            if (length < 4 || i + length > b.Length) return null;
            var part = b.Slice(i, length);
            i += length;

            var notes = kind is >= 0xE0 and <= 0xEF or 0xFE;
            // Colours need three of them: JFIF, the colour profile and Adobe's colour order.
            var colour = kind == 0xE0 && part[4..].StartsWith("JFIF\0"u8)
                || kind == 0xE2 && part[4..].StartsWith("ICC_PROFILE\0"u8)
                || kind == 0xEE && part[4..].StartsWith("Adobe"u8);
            if (!notes || colour) clean.Write(part);
            if (kind != 0xDA) continue;

            // The picture follows, until a marker that isn't part of it.
            picture = true;
            var from = i;
            while (i + 1 < b.Length && !(b[i] == 0xFF && b[i + 1] is not (0x00 or 0xFF or >= 0xD0 and <= 0xD7))) i++;
            if (i + 1 >= b.Length) return null;
            clean.Write(b[from..i]);
        }
        if (!picture) return null;
        clean.Write([0xFF, 0xD9]);
        return clean.ToArray();
    }

    private static byte[]? Png(ReadOnlySpan<byte> b)
    {
        using var clean = new MemoryStream(b.Length);
        clean.Write(b[..8]);
        for (var i = 8; i + 12 <= b.Length;)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(b[i..]);
            if (length > b.Length - i - 12) return null;
            var part = b.Slice(i, (int)length + 12);
            i += part.Length;
            var kind = part.Slice(4, 4);
            if (IsPngPicture(kind)) clean.Write(part);
            if (kind.SequenceEqual("IEND"u8)) return clean.ToArray();
        }
        return null;
    }

    private static bool IsPngPicture(ReadOnlySpan<byte> kind) =>
        kind.SequenceEqual("IHDR"u8) || kind.SequenceEqual("PLTE"u8) || kind.SequenceEqual("IDAT"u8) || kind.SequenceEqual("IEND"u8)
        || kind.SequenceEqual("tRNS"u8) || kind.SequenceEqual("gAMA"u8) || kind.SequenceEqual("cHRM"u8) || kind.SequenceEqual("sRGB"u8)
        || kind.SequenceEqual("iCCP"u8) || kind.SequenceEqual("sBIT"u8) || kind.SequenceEqual("pHYs"u8);

    private static byte[]? WebP(ReadOnlySpan<byte> b)
    {
        using var clean = new MemoryStream(b.Length);
        clean.Write(b[..12]);
        var picture = false;
        var size = BinaryPrimitives.ReadUInt32LittleEndian(b[4..]);
        if (size > b.Length - 8) return null;
        var end = (int)size + 8;
        for (var i = 12; i + 8 <= end;)
        {
            var length = BinaryPrimitives.ReadUInt32LittleEndian(b[(i + 4)..]);
            if (length > end - i - 8) return null;
            var part = b.Slice(i, (int)Math.Min(8 + length + (length & 1), end - i));
            i += part.Length;
            var kind = part[..4];
            if (kind.SequenceEqual("VP8X"u8))
            {
                if (length < 10) return null;
                var header = part.ToArray();
                header[8] &= 0xF3; // Says there is no EXIF and no XMP any more.
                clean.Write(header);
                continue;
            }
            var isPicture = kind.SequenceEqual("VP8 "u8) || kind.SequenceEqual("VP8L"u8) || kind.SequenceEqual("ANMF"u8);
            picture |= isPicture;
            if (!isPicture && !kind.SequenceEqual("ALPH"u8) && !kind.SequenceEqual("ANIM"u8) && !kind.SequenceEqual("ICCP"u8)) continue;
            clean.Write(part);
            if (part.Length % 2 == 1) clean.WriteByte(0);
        }
        if (!picture) return null;
        var bytes = clean.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)bytes.Length - 8);
        return bytes;
    }
}
