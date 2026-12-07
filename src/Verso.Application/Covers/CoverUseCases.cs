using Verso.Application.Books;
using Verso.Application.Common;

namespace Verso.Application.Covers;

/// <summary>Reads a stored cover for GET /api/covers/{id}.</summary>
public sealed class GetCover(ICoverStorage storage)
{
    public async Task<Stream> HandleAsync(Guid id, CancellationToken cancellationToken) =>
        await storage.OpenReadAsync(id, cancellationToken) ?? throw new NotFoundException("Cover not found.");
}

/// <summary>
/// Sets the user's own photo of a copy (for example the signed title page), shown instead of the edition's
/// cover (docs/SPEC.md 10). The previous photo, if any, is deleted.
/// </summary>
public sealed class SetCopyCover(
    ICopyRepository copies, IEditionRepository editions, ITagRepository tags, CoverImages coverImages,
    ICoverStorage storage, IUnitOfWork unitOfWork, TimeProvider time)
{
    public async Task<CopyDto> HandleAsync(Guid copyId, byte[] data, CancellationToken cancellationToken)
    {
        var copy = await copies.FindByIdAsync(copyId, cancellationToken) ?? throw new NotFoundException("Book not found.");
        var previous = copy.UserCoverImageId;

        var coverId = await coverImages.StoreUploadAsync(data, cancellationToken);
        copy.SetUserCover(coverId, time.GetUtcNow());
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await storage.DeleteAsync(coverId, CancellationToken.None); // don't leave an unreferenced file behind
            throw;
        }

        if (previous is { } old)
        {
            await storage.DeleteAsync(old, CancellationToken.None);
        }

        return await GetCopy.ToDtoAsync(copy, editions, tags, cancellationToken);
    }
}

/// <summary>Removes the user's photo of a copy, so the edition's cover (or the placeholder) shows again.</summary>
public sealed class RemoveCopyCover(
    ICopyRepository copies, IEditionRepository editions, ITagRepository tags, ICoverStorage storage,
    IUnitOfWork unitOfWork, TimeProvider time)
{
    public async Task<CopyDto> HandleAsync(Guid copyId, CancellationToken cancellationToken)
    {
        var copy = await copies.FindByIdAsync(copyId, cancellationToken) ?? throw new NotFoundException("Book not found.");
        if (copy.UserCoverImageId is { } old)
        {
            copy.SetUserCover(null, time.GetUtcNow());
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await storage.DeleteAsync(old, CancellationToken.None);
        }

        return await GetCopy.ToDtoAsync(copy, editions, tags, cancellationToken);
    }
}
