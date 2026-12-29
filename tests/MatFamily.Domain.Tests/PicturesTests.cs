using System.Buffers.Binary;
using System.Text;
using MatFamily.Domain.Photos;

namespace MatFamily.Domain.Tests;

/// <summary>An uploaded picture: told by its bytes, measured, and without what a camera wrote into it.</summary>
public sealed class PicturesTests
{
    private const string Secret = "N 52 31 GPS";

    [Theory]
    [InlineData(1, 40, 30)]
    [InlineData(6, 30, 40)]
    public void A_jpeg_loses_its_place_but_not_its_direction(int orientation, int width, int height)
    {
        var picture = Pictures.Read(Jpeg(orientation))!;
        Assert.Equal(("image/jpeg", width, height), (picture.ContentType, picture.Width, picture.Height));
        Assert.DoesNotContain(Secret, Encoding.Latin1.GetString(picture.Bytes));
        Assert.Equal([0xFF, 0xD8], picture.Bytes[..2]);
        Assert.Equal([0xFF, 0xD9], picture.Bytes[^2..]);

        // reading it again gives the same: nothing is lost a second time
        Assert.Equal(picture.Bytes, Pictures.Read(picture.Bytes)!.Bytes);
        Assert.Equal((width, height), (Pictures.Read(picture.Bytes)!.Width, Pictures.Read(picture.Bytes)!.Height));
    }

    [Fact]
    public void What_hangs_on_after_the_picture_is_cut_off()
        => Assert.DoesNotContain("<script>", Encoding.Latin1.GetString(Pictures.Read([.. Jpeg(1), .. "<script>alert(1)</script>"u8])!.Bytes));

    [Fact]
    public void A_png_loses_its_texts()
    {
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. Chunk("IHDR", [0, 0, 0, 7, 0, 0, 0, 5, 8, 2, 0, 0, 0]), .. Chunk("tEXt", Encoding.ASCII.GetBytes(Secret)), .. Chunk("IDAT", [1, 2, 3]), .. Chunk("IEND", []), 9, 9];
        var picture = Pictures.Read(png)!;
        Assert.Equal(("image/png", 7, 5), (picture.ContentType, picture.Width, picture.Height));
        Assert.DoesNotContain(Secret, Encoding.Latin1.GetString(picture.Bytes));
        Assert.Equal("IEND", Encoding.ASCII.GetString(picture.Bytes[^8..^4]));
    }

    [Fact]
    public void A_webp_loses_its_exif()
    {
        byte[] body = [.. Riff("VP8X", [0x08, 0, 0, 0, 99, 0, 0, 49, 0, 0]), .. Riff("VP8 ", [1, 2, 3, 4]), .. Riff("EXIF", Encoding.ASCII.GetBytes(Secret + "!"))];
        byte[] webp = [.. "RIFF"u8, .. Little((uint)body.Length + 4), .. "WEBP"u8, .. body];
        var picture = Pictures.Read(webp)!;
        Assert.Equal(("image/webp", 100, 50), (picture.ContentType, picture.Width, picture.Height));
        Assert.DoesNotContain(Secret, Encoding.Latin1.GetString(picture.Bytes));
        Assert.Equal((uint)picture.Bytes.Length - 8, BinaryPrimitives.ReadUInt32LittleEndian(picture.Bytes.AsSpan(4)));
    }

    [Fact]
    public void Everything_else_is_no_picture()
    {
        Assert.Null(Pictures.Read([]));
        Assert.Null(Pictures.Read("<svg xmlns='http://www.w3.org/2000/svg'/>"u8));
        Assert.Null(Pictures.Read("GIF89a"u8));
    }

    /// <summary>A picture cut off anywhere, or with a wrong length in it, never throws.</summary>
    [Fact]
    public void A_broken_picture_is_none()
    {
        var jpeg = Jpeg(6);
        for (var n = 0; n < jpeg.Length; n++)
        {
            _ = Pictures.Read(jpeg.AsSpan(0, n));
            var bent = jpeg.ToArray();
            bent[n] = 0xFF;
            _ = Pictures.Read(bent);
        }
    }

    private static byte[] Jpeg(int orientation)
    {
        byte[] exif = [.. "Exif\0\0"u8, .. "II*\0"u8, 8, 0, 0, 0, 1, 0, 0x12, 0x01, 3, 0, 1, 0, 0, 0, (byte)orientation, 0, 0, 0, 0, 0, 0, 0, .. Encoding.ASCII.GetBytes(Secret)];
        return [0xFF, 0xD8, .. Segment(0xE1, exif), .. Segment(0xC0, [8, 0, 30, 0, 40, 1, 1, 0x11, 0]), .. Segment(0xDA, [1, 1, 0, 0, 63, 0]), 1, 2, 3, 0xFF, 0xD9];
    }

    private static byte[] Segment(byte marker, byte[] data) => [0xFF, marker, (byte)((data.Length + 2) >> 8), (byte)(data.Length + 2), .. data];

    private static byte[] Chunk(string type, byte[] data) => [0, 0, 0, (byte)data.Length, .. Encoding.ASCII.GetBytes(type), .. data, 0, 0, 0, 0];

    private static byte[] Riff(string type, byte[] data) => [.. Encoding.ASCII.GetBytes(type), .. Little((uint)data.Length), .. data, .. new byte[data.Length % 2]];

    private static byte[] Little(uint value) => [(byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24)];
}
