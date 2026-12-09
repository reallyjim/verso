using SkiaSharp;
using Verso.Application.Covers;
using Verso.Infrastructure.Covers;

namespace Verso.Integration.Tests.Covers;

/// <summary>The real image checks and re-encoding (docs/SPEC.md 10), with the native SkiaSharp library.</summary>
public sealed class SkiaImageProcessorTests
{
    private readonly SkiaImageProcessor _processor = new();

    private static SKBitmap Decode(byte[] jpeg)
    {
        using var codec = SKCodec.Create(new SKMemoryStream(jpeg));
        Assert.Equal(SKEncodedImageFormat.Jpeg, codec.EncodedFormat);
        return SKBitmap.Decode(jpeg);
    }

    private static bool IsReddish(SKColor c) => c.Red > 200 && c.Blue < 80;

    private static bool IsBluish(SKColor c) => c.Blue > 200 && c.Red < 80;

    [Theory]
    [InlineData(SKEncodedImageFormat.Jpeg)]
    [InlineData(SKEncodedImageFormat.Png)]
    [InlineData(SKEncodedImageFormat.Webp)]
    public void Accepts_jpeg_png_and_webp_and_always_returns_a_jpeg(SKEncodedImageFormat format)
    {
        using var result = Decode(_processor.ToCoverJpeg(TestImages.Make(200, 300, format)));

        Assert.Equal((200, 300), (result.Width, result.Height));
        Assert.True(IsReddish(result.GetPixel(10, 150)));
        Assert.True(IsBluish(result.GetPixel(190, 150)));
    }

    [Fact]
    public void Scales_large_pictures_down_keeping_the_shape()
    {
        using var result = Decode(_processor.ToCoverJpeg(TestImages.Make(3000, 2000)));

        Assert.Equal((CoverLimits.MaxSide, 800), (result.Width, result.Height));
    }

    [Fact]
    public void Puts_transparent_pngs_on_white()
    {
        using var result = Decode(_processor.ToCoverJpeg(TestImages.Make(100, 100, SKEncodedImageFormat.Png, transparent: true)));

        var corner = result.GetPixel(90, 50); // the transparent half
        Assert.True(corner is { Red: > 240, Green: > 240, Blue: > 240 });
    }

    [Fact]
    public void Applies_the_camera_rotation_and_drops_all_metadata()
    {
        // 200 wide, 100 tall, "turn 90° clockwise to view": upright it is 100 wide and 200 tall, with the
        // red (left) half on top.
        var photo = TestImages.WithExif(TestImages.Make(200, 100), orientation: 6);

        var jpeg = _processor.ToCoverJpeg(photo);

        using var result = Decode(jpeg);
        Assert.Equal((100, 200), (result.Width, result.Height));
        Assert.True(IsReddish(result.GetPixel(50, 10)));
        Assert.True(IsBluish(result.GetPixel(50, 190)));
        Assert.DoesNotContain("Exif", System.Text.Encoding.ASCII.GetString(jpeg), StringComparison.Ordinal);
        Assert.DoesNotContain("GPS", System.Text.Encoding.ASCII.GetString(jpeg), StringComparison.Ordinal);
    }

    [Fact]
    public void Refuses_files_that_are_not_pictures()
    {
        Assert.Throws<InvalidImageException>(() => _processor.ToCoverJpeg("<html>not an image</html>"u8.ToArray()));
        Assert.Throws<InvalidImageException>(() => _processor.ToCoverJpeg([]));
    }

    [Fact]
    public void Refuses_other_image_formats()
    {
        var gif = Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7"); // a 1x1 GIF

        Assert.Throws<InvalidImageException>(() => _processor.ToCoverJpeg(gif));
    }

    [Fact]
    public void Refuses_a_truncated_picture()
    {
        var jpeg = TestImages.Make(400, 400);

        Assert.Throws<InvalidImageException>(() => _processor.ToCoverJpeg(jpeg[..(jpeg.Length / 2)]));
    }

    [Fact]
    public void Refuses_huge_dimensions_before_decoding()
    {
        Assert.Throws<InvalidImageException>(() => _processor.ToCoverJpeg(TestImages.PngHeaderOnly(20_000, 20_000)));
    }

    [Theory]
    [InlineData(99, 300)]
    [InlineData(300, 99)]
    [InlineData(1, 1)] // the transparent "no cover" picture some services return
    public void A_picture_under_100_pixels_on_a_side_is_refused(int width, int height) =>
        Assert.Throws<InvalidImageException>(() => _processor.ToCoverJpeg(TestImages.Make(width, height, SKEncodedImageFormat.Png, transparent: true)));
}
