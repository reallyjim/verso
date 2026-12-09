using SkiaSharp;
using Verso.Application.Covers;

namespace Verso.Infrastructure.Covers;

/// <summary>
/// <see cref="IImageProcessor"/> with SkiaSharp. Every picture is fully decoded (so a file that only looks like
/// an image is refused), turned upright, scaled down to at most <see cref="CoverLimits.MaxSide"/> pixels, put
/// on a white background (for transparent PNGs) and saved as a new JPEG. Nothing of the original file but its
/// pixels survives, so metadata such as a phone's GPS position is gone.
/// </summary>
public sealed class SkiaImageProcessor : IImageProcessor
{
    private const int JpegQuality = 85;

    private static readonly SKEncodedImageFormat[] Accepted =
        [SKEncodedImageFormat.Jpeg, SKEncodedImageFormat.Png, SKEncodedImageFormat.Webp];

    public byte[] ToCoverJpeg(byte[] data)
    {
        using var codec = SKCodec.Create(new SKMemoryStream(data))
            ?? throw new InvalidImageException("This file is not a picture. Use a JPEG, PNG or WebP image.");
        if (!Accepted.Contains(codec.EncodedFormat))
        {
            throw new InvalidImageException("Use a JPEG, PNG or WebP image.");
        }

        var (width, height) = (codec.Info.Width, codec.Info.Height);
        if (width < 1 || height < 1 || (long)width * height > CoverLimits.MaxPixels)
        {
            throw new InvalidImageException("The picture's dimensions are too large.");
        }

        if (width < CoverLimits.MinSide || height < CoverLimits.MinSide)
        {
            throw new InvalidImageException($"The picture is too small. Use one at least {CoverLimits.MinSide} pixels on each side.");
        }

        var info = new SKImageInfo(width, height, SKImageInfo.PlatformColorType, SKAlphaType.Premul);
        using var decoded = new SKBitmap(info);
        if (codec.GetPixels(info, decoded.GetPixels()) != SKCodecResult.Success)
        {
            throw new InvalidImageException("The picture is damaged or incomplete.");
        }

        using var scaled = ScaleDown(decoded);
        using var upright = Upright(scaled, codec.EncodedOrigin);
        using var image = SKImage.FromBitmap(upright);
        using var jpeg = image.Encode(SKEncodedImageFormat.Jpeg, JpegQuality);
        return jpeg.ToArray();
    }

    private static SKBitmap ScaleDown(SKBitmap source)
    {
        var scale = Math.Min(1.0, (double)CoverLimits.MaxSide / Math.Max(source.Width, source.Height));
        var size = new SKImageInfo(
            Math.Max(1, (int)Math.Round(source.Width * scale)),
            Math.Max(1, (int)Math.Round(source.Height * scale)),
            source.ColorType,
            source.AlphaType);
        return source.Resize(size, new SKSamplingOptions(SKCubicResampler.Mitchell))
            ?? throw new InvalidImageException("The picture could not be resized.");
    }

    /// <summary>
    /// Phones store photos as the sensor saw them and record the camera's rotation in metadata (EXIF
    /// orientation). Because the new JPEG has no metadata, the rotation is applied to the pixels instead.
    /// Each matrix maps a source pixel (x, y) to its upright position.
    /// </summary>
    private static SKBitmap Upright(SKBitmap source, SKEncodedOrigin origin)
    {
        float w = source.Width, h = source.Height;
        var (matrix, swap) = origin switch
        {
            SKEncodedOrigin.TopRight => (Matrix(-1, 0, w, 0, 1, 0), false), // mirrored
            SKEncodedOrigin.BottomRight => (Matrix(-1, 0, w, 0, -1, h), false), // upside down
            SKEncodedOrigin.BottomLeft => (Matrix(1, 0, 0, 0, -1, h), false), // mirrored upside down
            SKEncodedOrigin.LeftTop => (Matrix(0, 1, 0, 1, 0, 0), true), // transposed
            SKEncodedOrigin.RightTop => (Matrix(0, -1, h, 1, 0, 0), true), // turned 90° clockwise
            SKEncodedOrigin.RightBottom => (Matrix(0, -1, h, -1, 0, w), true), // transversed
            SKEncodedOrigin.LeftBottom => (Matrix(0, 1, 0, -1, 0, w), true), // turned 90° anticlockwise
            _ => (SKMatrix.Identity, false),
        };

        var result = new SKBitmap(new SKImageInfo(
            swap ? source.Height : source.Width, swap ? source.Width : source.Height, SKColorType.Rgba8888, SKAlphaType.Opaque));
        using var canvas = new SKCanvas(result);
        canvas.Clear(SKColors.White);
        canvas.SetMatrix(matrix);
        using var image = SKImage.FromBitmap(source);
        canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest)); // whole-pixel moves: no blurring

        return result;
    }

    // x' = a*x + b*y + c;  y' = d*x + e*y + f
    private static SKMatrix Matrix(float a, float b, float c, float d, float e, float f) => new(a, b, c, d, e, f, 0, 0, 1);
}
