using Verso.Application.Common;

namespace Verso.Application.Covers;

/// <summary>Turns a downloaded or uploaded picture into a stored cover and returns its new opaque ID.</summary>
public sealed class CoverImages(IImageProcessor images, ICoverStorage storage, ICoverDownloader downloader)
{
    /// <summary>
    /// Downloads, checks and stores a provider's cover. Never fails the caller: a missing or broken cover just
    /// means the book shows the placeholder, so a lookup still succeeds (docs/SPEC.md 8.4 and 10).
    /// </summary>
    public async Task<Guid?> TryStoreDownloadAsync(Uri url, CancellationToken cancellationToken)
    {
        var data = await downloader.DownloadAsync(url, cancellationToken);
        if (data is null)
        {
            return null;
        }

        try
        {
            return await StoreAsync(data, cancellationToken);
        }
        catch (InvalidImageException)
        {
            return null; // e.g. a provider's "no cover" placeholder in an odd format
        }
    }

    /// <summary>Checks and stores an uploaded picture. Throws a validation error on the "file" field if it is not a usable image.</summary>
    public async Task<Guid> StoreUploadAsync(byte[] data, CancellationToken cancellationToken)
    {
        if (data.Length == 0)
        {
            throw ValidationFailedException.For("file", "Choose a picture to upload.");
        }

        if (data.Length > CoverLimits.MaxBytes)
        {
            throw ValidationFailedException.For("file", "The picture is larger than 5 MB.");
        }

        try
        {
            return await StoreAsync(data, cancellationToken);
        }
        catch (InvalidImageException e)
        {
            throw ValidationFailedException.For("file", e.Message);
        }
    }

    private async Task<Guid> StoreAsync(byte[] data, CancellationToken cancellationToken)
    {
        var jpeg = images.ToCoverJpeg(data);
        // A random (version 4) GUID, not a time-ordered one: cover IDs are the only key to an image, so
        // they must not be guessable.
        var id = Guid.NewGuid();
        await storage.SaveAsync(id, jpeg, cancellationToken);
        return id;
    }
}
