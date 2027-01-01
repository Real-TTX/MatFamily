using System.Buffers.Binary;

namespace MatFamily.Domain.Photos;

/// <summary>A picture as it is stored: cleaned, with its type and its size in pixels as it is shown.</summary>
public sealed record Picture(byte[] Bytes, string ContentType, int Width, int Height);

/// <summary>
/// Reads an uploaded picture without decoding it: only JPEG, PNG and WebP, told by their bytes and not by their name, and rewritten without what a camera adds – the place it
/// was taken above all. Only the direction to show a JPEG in is kept. What a phone hangs on behind the picture (a smaller one with data of its own, a film) goes too.
/// </summary>
public static class Pictures
{
    private const int MaxSide = 20000;

    /// <summary>The cleaned picture; null when the bytes are none of the known kinds or broken.</summary>
    public static Picture? Read(ReadOnlySpan<byte> bytes)
    {
        try
        {
            var picture = bytes switch
            {
                [0xFF, 0xD8, 0xFF, ..] => Jpeg(bytes),
                [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, ..] => Png(bytes),
                [0x52, 0x49, 0x46, 0x46, _, _, _, _, 0x57, 0x45, 0x42, 0x50, ..] => WebP(bytes),
                _ => null,
            };
            return picture is { Width: > 0 and <= MaxSide, Height: > 0 and <= MaxSide } ? picture : null;
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or IndexOutOfRangeException)
        {
            return null; // cut off in the middle
        }
    }

    /// <summary>
    /// Segment by segment up to the first end of the picture (FFD9). A progressive one has several scans, each with its data behind it and tables in between. A picture that is cut
    /// off or damaged behind its first scan header ends there: browsers show what there is of it.
    /// </summary>
    private static Picture? Jpeg(ReadOnlySpan<byte> b)
    {
        using var body = new MemoryStream(b.Length);
        var orientation = 1;
        int width = 0, height = 0;
        var at = 2;
        bool started = false, inScan = false; // a scan has begun; its data is what comes next
        while (true)
        {
            if (started)
            {
                var next = NextMarker(b, at);
                if (inScan)
                {
                    body.Write(b[at..next]);
                }

                at = next;
            }
            else if (b[at] != 0xFF)
            {
                return null;
            }

            while (at + 1 < b.Length && b[at + 1] == 0xFF)
            {
                at++; // fill bytes
            }

            var length = at + 4 <= b.Length ? BinaryPrimitives.ReadUInt16BigEndian(b[(at + 2)..]) : 0;
            if (at + 1 >= b.Length || b[at + 1] is 0xD8 or 0xD9 || length < 2 || at + 2 + length > b.Length)
            {
                if (!started)
                {
                    return null;
                }

                break;
            }

            var marker = b[at + 1];
            var segment = b.Slice(at, length + 2);
            if (width == 0 && marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                height = BinaryPrimitives.ReadUInt16BigEndian(segment[5..]);
                width = BinaryPrimitives.ReadUInt16BigEndian(segment[7..]);
            }

            if (!started && marker == 0xE1 && segment.Length > 10 && segment.Slice(4, 6).SequenceEqual("Exif\0\0"u8))
            {
                orientation = Orientation(segment[10..]) ?? orientation;
            }

            if (IsNeeded(marker, segment[4..]))
            {
                body.Write(segment);
            }

            at += segment.Length;
            inScan = marker == 0xDA;
            started |= inScan;
        }

        using var output = new MemoryStream((int)body.Length + 40);
        output.Write([0xFF, 0xD8]);
        if (orientation is > 1 and <= 8)
        {
            output.Write([0xFF, 0xE1, 0, 34, .. "Exif\0\0"u8, .. "MM\0*"u8, 0, 0, 0, 8, 0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, (byte)orientation, 0, 0, 0, 0, 0, 0]);
        }

        output.Write(body.GetBuffer().AsSpan(0, (int)body.Length));
        output.Write([0xFF, 0xD9]);
        return orientation is >= 5 and <= 8 ? new Picture(output.ToArray(), "image/jpeg", height, width) : new Picture(output.ToArray(), "image/jpeg", width, height);
    }

    /// <summary>
    /// JFIF (APP0), the colour profile (APP2) and how the colours are stored (APP14) are needed to show a JPEG; the other APPn and comments are not. APP2 is also where the list of the
    /// pictures behind this one is (MPF), which are cut off.
    /// </summary>
    private static bool IsNeeded(byte marker, ReadOnlySpan<byte> data) => marker switch
    {
        0xE2 => data.StartsWith("ICC_PROFILE\0"u8),
        0xE0 or 0xEE => true,
        (>= 0xE1 and <= 0xEF) or 0xFE => false,
        _ => true,
    };

    /// <summary>
    /// The next marker of a segment or of an end. In the data of a scan FF00 is a byte of it and FFD0 to FFD7 are its restart markers; a code no JPEG has (FF01 to FFBF) is a damage in it.
    /// </summary>
    private static int NextMarker(ReadOnlySpan<byte> b, int at)
    {
        while (b[at..].IndexOf((byte)0xFF) is >= 0 and var step)
        {
            at += step;
            if (at + 1 >= b.Length)
            {
                return at;
            }

            if (b[at + 1] is >= 0xC0 and not (>= 0xD0 and <= 0xD7) and not 0xFF)
            {
                return at;
            }

            at += b[at + 1] == 0xFF ? 1 : 2;
        }

        return b.Length;
    }

    /// <summary>The tag 0x0112 of the first directory of the TIFF block.</summary>
    private static int? Orientation(ReadOnlySpan<byte> tiff)
    {
        if (tiff.Length < 14)
        {
            return null;
        }

        var little = tiff[0] == (byte)'I';
        int Short(ReadOnlySpan<byte> s) => little ? BinaryPrimitives.ReadUInt16LittleEndian(s) : BinaryPrimitives.ReadUInt16BigEndian(s);
        var start = little ? BinaryPrimitives.ReadUInt32LittleEndian(tiff[4..]) : BinaryPrimitives.ReadUInt32BigEndian(tiff[4..]);
        if (start > tiff.Length - 2)
        {
            return null;
        }

        var directory = tiff[(int)start..];
        var count = Short(directory);
        for (var i = 0; i < count && 2 + (i * 12) + 12 <= directory.Length; i++)
        {
            var entry = directory.Slice(2 + (i * 12), 12);
            if (Short(entry) == 0x0112)
            {
                return Short(entry[8..]);
            }
        }

        return null;
    }

    private static Picture? Png(ReadOnlySpan<byte> b)
    {
        using var output = new MemoryStream(b.Length);
        output.Write(b[..8]);
        int width = 0, height = 0;
        var at = 8;
        while (at < b.Length)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(b[at..]);
            var chunk = b.Slice(at, checked((int)Math.Min(length, int.MaxValue - 12)) + 12);
            var type = chunk.Slice(4, 4);
            if (type.SequenceEqual("IHDR"u8))
            {
                width = (int)Math.Min(BinaryPrimitives.ReadUInt32BigEndian(chunk[8..]), int.MaxValue);
                height = (int)Math.Min(BinaryPrimitives.ReadUInt32BigEndian(chunk[12..]), int.MaxValue);
            }

            if (!(type.SequenceEqual("eXIf"u8) || type.SequenceEqual("tEXt"u8) || type.SequenceEqual("zTXt"u8) || type.SequenceEqual("iTXt"u8) || type.SequenceEqual("tIME"u8)))
            {
                output.Write(chunk);
            }

            at += chunk.Length;
            if (type.SequenceEqual("IEND"u8))
            {
                return new Picture(output.ToArray(), "image/png", width, height);
            }
        }

        return null;
    }

    private static Picture? WebP(ReadOnlySpan<byte> b)
    {
        using var output = new MemoryStream(b.Length);
        output.Write(b[..12]);
        int width = 0, height = 0;
        var at = 12;
        var end = Math.Min(b.Length, BinaryPrimitives.ReadUInt32LittleEndian(b[4..]) + 8L);
        while (at + 8 <= end)
        {
            var length = BinaryPrimitives.ReadUInt32LittleEndian(b[(at + 4)..]);
            var chunk = b.Slice(at, checked((int)Math.Min(length, int.MaxValue - 9)) + 8);
            var type = chunk[..4];
            var data = chunk[8..];
            if (type.SequenceEqual("VP8X"u8))
            {
                width = 1 + (data[4] | (data[5] << 8) | (data[6] << 16));
                height = 1 + (data[7] | (data[8] << 8) | (data[9] << 16));
                var clean = chunk.ToArray();
                clean[8] &= 0xF3; // no EXIF, no XMP any more
                output.Write(clean);
            }
            else if (!type.SequenceEqual("EXIF"u8) && !type.SequenceEqual("XMP "u8))
            {
                if (width == 0 && type.SequenceEqual("VP8 "u8))
                {
                    width = BinaryPrimitives.ReadUInt16LittleEndian(data[6..]) & 0x3FFF;
                    height = BinaryPrimitives.ReadUInt16LittleEndian(data[8..]) & 0x3FFF;
                }
                else if (width == 0 && type.SequenceEqual("VP8L"u8))
                {
                    var bits = BinaryPrimitives.ReadUInt32LittleEndian(data[1..]);
                    width = (int)(bits & 0x3FFF) + 1;
                    height = (int)((bits >> 14) & 0x3FFF) + 1;
                }

                output.Write(chunk);
                if (chunk.Length % 2 == 1)
                {
                    output.WriteByte(0);
                }
            }

            at += chunk.Length + (chunk.Length % 2);
        }

        var bytes = output.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)(bytes.Length - 8));
        return new Picture(bytes, "image/webp", width, height);
    }
}
