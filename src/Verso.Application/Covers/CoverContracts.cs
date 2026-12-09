namespace Verso.Application.Covers;

/// <summary>
/// Where cover images live (docs/SPEC.md 10): a mounted volume in v1, cloud object storage later. Images are
/// stored and served by opaque ID only, never by ISBN or file name, and never change once stored: a new
/// picture gets a new ID, so browsers may cache them for good.
/// </summary>
public interface ICoverStorage
{
    Task SaveAsync(Guid id, byte[] jpeg, CancellationToken cancellationToken);

    /// <summary>The stored JPEG, or null when there is no such cover.</summary>
    Task<Stream?> OpenReadAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Removes the cover; a missing one is ignored.</summary>
    Task DeleteAsync(Guid id, CancellationToken cancellationToken);
}

/// <summary>
/// Checks that bytes really are a JPEG, PNG or WebP image by decoding them, and re-encodes the picture as a
/// plain JPEG, refusing pictures under <see cref="CoverLimits.MinSide"/> pixels. Re-encoding drops all metadata (camera, GPS location, ...) and anything hidden in the file
/// (docs/SPEC.md 10). Throws <see cref="InvalidImageException"/> for anything else.
/// </summary>
public interface IImageProcessor
{
    byte[] ToCoverJpeg(byte[] data);
}

/// <summary>The file is not an image Verso accepts. The API returns 400 on the "file" field.</summary>
public sealed class InvalidImageException(string message) : Exception(message);

public static class CoverLimits
{
    /// <summary>
    /// Pictures smaller than this on either side are refused (docs/SPEC.md 10.5). That also rejects the 1x1
    /// "no cover" images some services return.
    /// </summary>
    public const int MinSide = 100;

    /// <summary>The largest file accepted, uploaded or downloaded (docs/SPEC.md 10).</summary>
    public const int MaxBytes = 5 * 1024 * 1024;

    /// <summary>Pictures are scaled down so their longer side is at most this many pixels.</summary>
    public const int MaxSide = 1200;

    /// <summary>Refuse to decode anything larger, so a tiny file cannot unpack into gigabytes of pixels.</summary>
    public const long MaxPixels = 50_000_000;
}
