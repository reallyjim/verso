using Verso.Application.Accounts;
using Verso.Application.Activity;
using Verso.Application.Books;
using Verso.Application.Common;
using Verso.Application.Covers;
using Verso.Application.Libraries;
using Verso.Application.Lookup;
using Verso.Domain.Accounts;
using Verso.Domain.Catalog;
using Verso.Domain.Common;
using Verso.Domain.Libraries;

namespace Verso.Application.Tests;

/// <summary>In-memory stand-ins for Identity and the database, so use cases can be tested on their own.</summary>
internal sealed class FakeInvitations : IInvitationRepository
{
    public List<Invitation> All { get; } = [];

    public void Add(Invitation invitation) => All.Add(invitation);

    public Task<Invitation?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(All.SingleOrDefault(i => i.Id == id));

    public Task<Invitation?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        Task.FromResult(All.SingleOrDefault(i => i.TokenHash == tokenHash));

    public Task<IReadOnlyList<Invitation>> ListOpenForEmailAsync(string email, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Invitation>>(All.Where(i => i.Email == email && i.AcceptedAt is null && i.RevokedAt is null).ToList());

    public Task<(IReadOnlyList<Invitation> Items, int Total)> ListAsync(Paging paging, CancellationToken cancellationToken) =>
        Task.FromResult<(IReadOnlyList<Invitation>, int)>((All.Skip(paging.Skip).Take(paging.PageSize).ToList(), All.Count));
}

internal sealed class FakeUserAccounts : IUserAccounts
{
    public List<(Guid Id, string Email, UserRole Role, bool MustChangePassword)> Users { get; } = [];

    public bool RolesEnsured { get; private set; }

    public Task EnsureRolesExistAsync(CancellationToken cancellationToken)
    {
        RolesEnsured = true;
        return Task.CompletedTask;
    }

    public Task<bool> AnyUsersAsync(CancellationToken cancellationToken) => Task.FromResult(Users.Count > 0);

    public Task<bool> EmailInUseAsync(string email, CancellationToken cancellationToken) =>
        Task.FromResult(Users.Any(u => u.Email == email));

    public Task<Guid> CreateAsync(string email, string password, UserRole role, bool mustChangePassword, CancellationToken cancellationToken)
    {
        if (password.Length < 12)
        {
            throw ValidationFailedException.For("password", "Passwords must be at least 12 characters.");
        }

        var id = Guid.CreateVersion7();
        Users.Add((id, email, role, mustChangePassword));
        return Task.FromResult(id);
    }

    public Task<PagedResult<UserSummary>> ListAsync(Paging paging, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not needed by these tests.");

    public Task<UserSummary?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Users.Where(u => u.Id == id)
            .Select(u => (UserSummary?)new UserSummary(u.Id, u.Email, u.Role, DateTimeOffset.UnixEpoch, null, u.MustChangePassword, null, null))
            .SingleOrDefault());

    public Task<int> CountEnabledAdminsAsync(CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not needed by these tests.");

    public Task SetDisabledAsync(Guid id, DateTimeOffset? disabledAt, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not needed by these tests.");

    public Task SetRoleAsync(Guid id, UserRole role, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not needed by these tests.");
}

internal sealed class FakeLibraries : ILibraryRepository
{
    public List<Library> All { get; } = [];

    public List<LibraryMembership> Memberships { get; } = [];

    /// <summary>How many books (Trash included) each library holds, for the emptiness check.</summary>
    public Dictionary<Guid, int> Books { get; } = [];

    public void Add(Library library) => All.Add(library);

    public void AddMembership(LibraryMembership membership) => Memberships.Add(membership);

    public Task<Library?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(All.SingleOrDefault(l => l.Id == id));

    public Task<LibraryMembership?> FindMembershipAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(Memberships.SingleOrDefault(m => m.UserId == userId));

    private LibrarySummary Summary(Library l) =>
        new(l.Id, l.Name, Memberships.Count(m => m.LibraryId == l.Id), Books.GetValueOrDefault(l.Id), l.CreatedAt);

    public Task<IReadOnlyList<LibrarySummary>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<LibrarySummary>>(All.Select(Summary).ToList());

    public Task<LibrarySummary?> FindSummaryAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(All.Where(l => l.Id == id).Select(Summary).Cast<LibrarySummary?>().SingleOrDefault());

    public Task RemoveAsync(Library library, CancellationToken cancellationToken)
    {
        All.Remove(library);
        return Task.CompletedTask;
    }

    public Task<bool> NameInUseAsync(string name, Guid? exceptId, CancellationToken cancellationToken) =>
        Task.FromResult(All.Any(l => l.Id != exceptId && string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase)));
}

internal sealed class FakeCurrentLibraryOfUser(Guid? libraryId = null) : ICurrentLibrary
{
    public Guid? LibraryId { get; } = libraryId ?? Guid.CreateVersion7();
}

internal sealed class FakeUnitOfWork : IUnitOfWork
{
    public int Saves { get; private set; }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        Saves++;
        return Task.CompletedTask;
    }

    // Concurrency checks are the database's job too; BookApiTests covers stale writes against Postgres.
    public void ExpectVersion(object entity, uint version)
    {
    }

    public void DiscardChanges()
    {
    }

    // Transactions are the database's job; the integration tests check that a failure rolls back.
    public Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken) => work(cancellationToken);
}

/// <summary>Keeps what use cases asked to log, so tests can check what was recorded without a database.</summary>
internal sealed class FakeActivityLog : IActivityLog
{
    public List<ActivityRecord> Records { get; } = [];

    public Task RecordAsync(ActivityRecord record, CancellationToken cancellationToken)
    {
        Records.Add(record);
        return Task.CompletedTask;
    }
}

internal sealed class FakeCurrentUser : ICurrentUser
{
    public Guid UserId { get; } = Guid.CreateVersion7();
}

internal sealed class FakeEditions : IEditionRepository
{
    public List<Edition> All { get; } = [];

    public void Add(Edition edition) => All.Add(edition);

    public Task<Edition?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(All.SingleOrDefault(e => e.Id == id));

    public Task<Edition?> FindByIsbnAsync(string isbn13, CancellationToken cancellationToken) =>
        Task.FromResult(All.SingleOrDefault(e => e.Isbn13 == isbn13));

    public Task<bool> IsbnInUseAsync(string isbn13, Guid? exceptEditionId, CancellationToken cancellationToken) =>
        Task.FromResult(All.Any(e => e.Isbn13 == isbn13 && e.Id != exceptEditionId));

    public Task<IReadOnlyList<Edition>> FindByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Edition>>(All.Where(e => ids.Contains(e.Id)).ToList());

    public Task<IReadOnlyList<Guid>> ListPendingCoverIdsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>(All.Where(e => e.CoverStatus == CoverStatus.Pending).Select(e => e.Id).ToList());

    /// <summary>The editions the current library owns, given by the test (the fake has no libraries).</summary>
    public HashSet<Guid> InLibrary { get; } = [];

    public Task<IReadOnlyList<Edition>> ListWithMissingCoverInLibraryAsync(DateTimeOffset notFoundBefore, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Edition>>(All.Where(e => InLibrary.Contains(e.Id) && e.CoverImageId is null && e.CanLookUpCover
            && (e.CoverStatus == CoverStatus.Pending
                || (e.CoverStatus == CoverStatus.NotFound && e.CoverCheckedAt < notFoundBefore))).ToList());
}

internal sealed class FakePeople : IPersonRepository
{
    public List<Person> All { get; } = [];

    public void Add(Person person) => All.Add(person);

    public Task<IReadOnlyList<Person>> FindByNormalizedNamesAsync(IReadOnlyCollection<string> normalizedNames, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Person>>(All.Where(p => normalizedNames.Contains(p.NormalizedName)).ToList());

    public Task<IReadOnlyList<Person>> FindByProviderKeysAsync(IReadOnlyCollection<string> providerKeys, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Person>>(All.Where(p => p.ProviderKey is not null && providerKeys.Contains(p.ProviderKey)).ToList());
}

/// <summary>The current library's copies; only what the lookup needs.</summary>
internal sealed class FakeCopies : ICopyRepository
{
    public List<Copy> All { get; } = [];

    public void Add(Copy copy) => All.Add(copy);

    public void Remove(Copy copy) => All.Remove(copy);

    public Task<Copy?> FindByIdAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(All.SingleOrDefault(c => c.Id == id));

    public Task<bool> AnyOfEditionAsync(Guid editionId, CancellationToken cancellationToken) => Task.FromResult(All.Any(c => c.EditionId == editionId));

    public Task<int> CountOfEditionAsync(Guid editionId, CancellationToken cancellationToken) => Task.FromResult(All.Count(c => c.EditionId == editionId));

    public Task<PagedResult<CopySummary>> ListAsync(CopyFilter filter, CopyOrder order, Paging paging, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not needed by these tests.");

    public Task<IReadOnlyList<Copy>> ListAllAsync(CopyFilter filter, CopyOrder order, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not needed by these tests.");

    public Task<Facets> GetFacetsAsync(CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not needed by these tests.");
}

/// <summary>A provider that answers from a canned result, counts its calls, and can be made to fail.</summary>
internal sealed class FakeProvider(BookMetadata? result = null, bool unavailable = false) : IBookMetadataProvider
{
    public int Calls { get; private set; }

    public Task<BookMetadata?> FindByIsbnAsync(Isbn isbn, CancellationToken cancellationToken)
    {
        Calls++;
        return unavailable ? throw new BookProviderUnavailableException("Fake") : Task.FromResult(result);
    }
}

internal sealed class FakeCoverStorage : ICoverStorage
{
    public Dictionary<Guid, byte[]> Files { get; } = [];

    public Task SaveAsync(Guid id, byte[] jpeg, CancellationToken cancellationToken)
    {
        Files[id] = jpeg;
        return Task.CompletedTask;
    }

    public Task<Stream?> OpenReadAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult<Stream?>(Files.TryGetValue(id, out var data) ? new MemoryStream(data) : null);

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        Files.Remove(id);
        return Task.CompletedTask;
    }
}

/// <summary>Treats bytes starting with "IMG" as a picture and turns them into "JPEG"; anything else is refused.</summary>
internal sealed class FakeImageProcessor : IImageProcessor
{
    public byte[] ToCoverJpeg(byte[] data) =>
        data is [(byte)'I', (byte)'M', (byte)'G', ..] ? "JPEG"u8.ToArray() : throw new InvalidImageException("Not a picture.");
}

internal sealed class FakeCoverQueue : ICoverQueue
{
    public List<Guid> Queued { get; } = [];

    public void Enqueue(Guid editionId) => Queued.Add(editionId);
}

/// <summary>A cover step that answers from a script and records that it was asked.</summary>
internal sealed class FakeCoverProvider(CoverSource source, byte[]? image = null, bool unavailable = false) : ICoverProvider
{
    public string Name => source.ToString();

    public CoverSource Source => source;

    public int Calls { get; private set; }

    public CoverQuery? LastQuery { get; private set; }

    public Task<CoverCandidate?> FindAsync(CoverQuery query, CancellationToken cancellationToken)
    {
        Calls++;
        LastQuery = query;
        return unavailable
            ? throw new BookProviderUnavailableException(Name)
            : Task.FromResult(image is null ? null : new CoverCandidate(image, "image/jpeg", source));
    }
}

internal sealed class FakeCoverRecords(CoverRecord? record = null, bool unavailable = false) : ICoverRecordSource
{
    public Task<CoverRecord?> FindAsync(string olid, CancellationToken cancellationToken) =>
        unavailable ? throw new BookProviderUnavailableException("Fake") : Task.FromResult(record);
}
