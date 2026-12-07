using System.Buffers.Binary;
using SkiaSharp;

namespace Verso.Integration.Tests.Covers;

/// <summary>Pictures made on the fly for tests, so no image files need to be kept for them.</summary>
internal static class TestImages
{
    /// <summary>A picture whose left half is red and right half blue, so a test can tell how it was rotated.</summary>
    public static byte[] Make(int width, int height, SKEncodedImageFormat format = SKEncodedImageFormat.Jpeg, bool transparent = false)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, transparent ? SKAlphaType.Unpremul : SKAlphaType.Opaque));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(transparent ? SKColors.Transparent : SKColors.Blue);
            using var red = new SKPaint { Color = SKColors.Red };
            canvas.DrawRect(0, 0, width / 2f, height, red);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, 90);
        return data.ToArray();
    }

    /// <summary>
    /// Adds an EXIF block with GPS-looking text and the given orientation (6 = "turn 90° clockwise to view")
    /// right after the JPEG's start marker, as a phone camera would.
    /// </summary>
    public static byte[] WithExif(byte[] jpeg, ushort orientation)
    {
        // TIFF header (little-endian), one IFD entry: Orientation (0x0112), SHORT, count 1.
        var tiff = new List<byte> { (byte)'I', (byte)'I', 42, 0, 8, 0, 0, 0, 1, 0, 0x12, 0x01, 3, 0, 1, 0, 0, 0 };
        tiff.AddRange([(byte)orientation, 0, 0, 0, 0, 0, 0, 0]);
        tiff.AddRange("GPS 33.7490N 84.3880W"u8.ToArray()); // stand-in for location data that must not survive
        var payload = "Exif\0\0"u8.ToArray().Concat(tiff).ToArray();
        var length = (ushort)(payload.Length + 2);
        byte[] segment = [0xFF, 0xE1, (byte)(length >> 8), (byte)length, .. payload];
        return [.. jpeg[..2], .. segment, .. jpeg[2..]];
    }

    /// <summary>A PNG header that claims the given size but has no pixel data: a "decompression bomb" probe.</summary>
    public static byte[] PngHeaderOnly(int width, int height)
    {
        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr, width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), height);
        ihdr[8] = 8; // bit depth
        ihdr[9] = 2; // colour type RGB
        byte[] typeAndData = [.. "IHDR"u8.ToArray(), .. ihdr];
        var crc = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crc, Crc32(typeAndData));
        return [137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, .. typeAndData, .. crc];
    }

    // PNG's CRC-32 (the zlib polynomial), small enough to write out rather than add a package for.
    private static uint Crc32(byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return ~crc;
    }
}
