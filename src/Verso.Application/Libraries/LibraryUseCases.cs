using Verso.Application.Accounts;
using Verso.Application.Activity;
using Verso.Application.Common;
using Verso.Domain.Activity;
using Verso.Domain.Libraries;

namespace Verso.Application.Libraries;

// Admin library management (docs/SPEC.md 5.1 and 7): list and create libraries, and move a user to another one.

public sealed class ListLibraries(ILibraryRepository libraries)
{
    public Task<IReadOnlyList<LibrarySummary>> HandleAsync(CancellationToken cancellationToken) =>
        libraries.ListAsync(cancellationToken);
}

/// <summary>Creates an empty library. Names are unique (ignoring case), so the admin's picker is unambiguous.</summary>
public sealed class CreateLibrary(
    ILibraryRepository libraries, ICurrentUser currentUser, IActivityLog activity, IUnitOfWork unitOfWork, TimeProvider time)
{
    public async Task<LibrarySummary> HandleAsync(string? name, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var library = Library.Create(name ?? string.Empty, currentUser.UserId, now);
        if (await libraries.NameInUseAsync(library.Name, null, cancellationToken))
        {
            throw ValidationFailedException.For("name", "A library with this name already exists.");
        }

        libraries.Add(library);
        await activity.RecordAsync(
            new ActivityRecord(ActivityAction.LibraryCreated, ActivityEntityType.Library, library.Id,
                $"Created the library '{library.Name}'"), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new LibrarySummary(library.Id, library.Name, 0, now);
    }
}

/// <summary>
/// Renames a library. The new name follows the same rules as a new library's: required, at most 100 characters,
/// and not used by another library (ignoring case). Changing only the capitalisation of its own name is allowed,
/// and saving the name it already has changes nothing and writes no activity entry. Members are not signed out:
/// nothing in the session holds the library's name.
/// </summary>
public sealed class RenameLibrary(ILibraryRepository libraries, IActivityLog activity, IUnitOfWork unitOfWork)
{
    public async Task<LibrarySummary> HandleAsync(Guid libraryId, string? name, CancellationToken cancellationToken)
    {
        var library = await libraries.FindAsync(libraryId, cancellationToken) ?? throw new NotFoundException("Library not found.");
        var from = library.Name;
        if (library.Rename(name ?? string.Empty))
        {
            if (await libraries.NameInUseAsync(library.Name, library.Id, cancellationToken))
            {
                throw ValidationFailedException.For("name", "A library with this name already exists.");
            }

            await activity.RecordAsync(
                new ActivityRecord(ActivityAction.LibraryRenamed, ActivityEntityType.Library, library.Id,
                    $"Renamed the library '{from}' to '{library.Name}'")
                {
                    Details = ActivityDetails.OfChanges([FieldChange.WithValues("Name", from, library.Name)]),
                }, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return (await libraries.ListAsync(cancellationToken)).Single(l => l.Id == library.Id);
    }
}

/// <summary>
/// Moves a user to another library. Their next request works in the new library (AuthSetup reads the
/// membership each time); the books they added stay in the library they were added to. Moving a user to the
/// library they are already in changes nothing.
/// </summary>
public sealed class MoveUserToLibrary(
    IUserAccounts accounts, ILibraryRepository libraries, IActivityLog activity, IUnitOfWork unitOfWork, TimeProvider time)
{
    public async Task<UserSummary> HandleAsync(Guid userId, Guid libraryId, CancellationToken cancellationToken)
    {
        var user = await accounts.FindAsync(userId, cancellationToken) ?? throw new NotFoundException("User not found.");
        var target = await libraries.FindAsync(libraryId, cancellationToken)
            ?? throw new NotFoundException("Library not found.");

        var membership = await libraries.FindMembershipAsync(userId, cancellationToken);
        var from = user.LibraryName;
        if (membership is null)
        {
            libraries.AddMembership(LibraryMembership.Create(userId, target.Id, time.GetUtcNow()));
        }
        else if (!membership.MoveTo(target.Id, time.GetUtcNow()))
        {
            return await accounts.FindAsync(userId, cancellationToken) ?? throw new NotFoundException("User not found.");
        }

        await activity.RecordAsync(
            new ActivityRecord(ActivityAction.UserMovedToLibrary, ActivityEntityType.User, userId,
                from is null ? $"Moved {user.Email} to the library '{target.Name}'" : $"Moved {user.Email} from '{from}' to '{target.Name}'")
            {
                Details = ActivityDetails.OfChanges([FieldChange.WithValues("Library", from, target.Name)]),
            }, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await accounts.FindAsync(userId, cancellationToken) ?? throw new NotFoundException("User not found.");
    }
}
