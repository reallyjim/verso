using Verso.Application.Common;
using Verso.Application.Covers;
using Verso.Application.Libraries;
using Verso.Domain.Catalog;
using Verso.Domain.Libraries;

namespace Verso.Application.Books;

/// <summary>Loads a copy of the current library with its edition and tag names. Another library's copy is "not found".</summary>
public sealed class GetCopy(ICopyRepository copies, IEditionRepository editions, ITagRepository tags)
{
    public async Task<CopyDto> HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        var copy = await copies.FindByIdAsync(id, cancellationToken) ?? throw new NotFoundException("Book not found.");
        return await ToDtoAsync(copy, editions, tags, cancellationToken);
    }

    internal static async Task<CopyDto> ToDtoAsync(
        Copy copy, IEditionRepository editions, ITagRepository tags, CancellationToken cancellationToken)
    {
        var edition = await editions.FindByIdAsync(copy.EditionId, cancellationToken)
            ?? throw new InvalidOperationException($"Copy {copy.Id} refers to a missing edition.");
        var tagNames = (await tags.FindByIdsAsync(copy.Tags.Select(t => t.TagId).ToList(), cancellationToken)).Select(t => t.Name);
        return copy.ToDto(edition, tagNames);
    }
}

/// <summary>The library page: the current library's copies, newest first. Search, filters and sort arrive in slice (g).</summary>
public sealed class ListCopies(ICopyRepository copies)
{
    public Task<PagedResult<CopySummary>> HandleAsync(Paging paging, CancellationToken cancellationToken) =>
        copies.ListAsync(paging, cancellationToken);
}

public sealed class CreateCopy(
    ICopyRepository copies, IEditionRepository editions, ITagRepository tags, EditionWriter editionWriter,
    TagResolver tagResolver, ICurrentLibrary currentLibrary, IUnitOfWork unitOfWork, TimeProvider time)
{
    public async Task<CopyDto> HandleAsync(CreateCopyCommand command, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var libraryId = currentLibrary.RequireId();

        var edition = command switch
        {
            { EditionId: { } editionId } => await editions.FindByIdAsync(editionId, cancellationToken)
                ?? throw ValidationFailedException.For("editionId", "This edition does not exist."),
            { Edition: { } input } => await editionWriter.CreateAsync(input, now, cancellationToken),
            _ => throw ValidationFailedException.For("edition", "Give an existing edition, a new one, or both to correct an existing one."),
        };

        if (command is { EditionId: not null, Edition: { } corrections })
        {
            // Corrections to a looked-up edition before saving the copy. docs/SPEC.md 5.4: in v1 this edits
            // the shared catalog record directly.
            if (command.EditionVersion is not { } editionVersion)
            {
                throw ValidationFailedException.For("editionVersion", "Send the edition's version with edition changes.");
            }

            unitOfWork.ExpectVersion(edition, editionVersion);
            await editionWriter.UpdateAsync(edition, corrections, now, cancellationToken);
        }

        var copy = Copy.Create(libraryId, edition.Id, command.Copy.ToDetails(), now);
        copy.SetTags(await tagResolver.ResolveAsync(libraryId, command.Copy.Tags, now, cancellationToken), now);
        copies.Add(copy);

        // One SaveChanges: a new edition, its people, new tags and the copy are stored together or not at all.
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await GetCopy.ToDtoAsync(copy, editions, tags, cancellationToken);
    }
}

public sealed class UpdateCopy(
    ICopyRepository copies, IEditionRepository editions, ITagRepository tags, EditionWriter editionWriter,
    TagResolver tagResolver, ICurrentLibrary currentLibrary, IUnitOfWork unitOfWork, TimeProvider time)
{
    public async Task<CopyDto> HandleAsync(Guid id, UpdateCopyCommand command, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var libraryId = currentLibrary.RequireId();
        var copy = await copies.FindByIdAsync(id, cancellationToken) ?? throw new NotFoundException("Book not found.");
        unitOfWork.ExpectVersion(copy, command.Version);

        if (command.Edition is { } editionInput)
        {
            if (command.EditionVersion is not { } editionVersion)
            {
                throw ValidationFailedException.For("editionVersion", "Send the edition's version with edition changes.");
            }

            // docs/SPEC.md 5.4: in v1 this edits the shared catalog record directly.
            var edition = await editions.FindByIdAsync(copy.EditionId, cancellationToken)
                ?? throw new InvalidOperationException($"Copy {copy.Id} refers to a missing edition.");
            unitOfWork.ExpectVersion(edition, editionVersion);
            await editionWriter.UpdateAsync(edition, editionInput, now, cancellationToken);
        }

        copy.Update(command.Copy.ToDetails(), now);
        copy.SetTags(await tagResolver.ResolveAsync(libraryId, command.Copy.Tags, now, cancellationToken), now);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await GetCopy.ToDtoAsync(copy, editions, tags, cancellationToken);
    }
}

/// <summary>Deletes a copy and the user's own photo of it. Its edition (and the edition's cover) stays in the shared catalog.</summary>
public sealed class DeleteCopy(ICopyRepository copies, ICoverStorage covers, IUnitOfWork unitOfWork)
{
    public async Task HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        var copy = await copies.FindByIdAsync(id, cancellationToken) ?? throw new NotFoundException("Book not found.");
        copies.Remove(copy);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (copy.UserCoverImageId is { } photo)
        {
            await covers.DeleteAsync(photo, CancellationToken.None);
        }
    }
}

/// <summary>The current library's tag names, for suggestions in the tag editor.</summary>
public sealed class ListTags(ITagRepository tags)
{
    public Task<IReadOnlyList<string>> HandleAsync(CancellationToken cancellationToken) => tags.ListNamesAsync(cancellationToken);
}
