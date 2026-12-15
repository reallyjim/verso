using Microsoft.Extensions.Time.Testing;
using Verso.Application.Common;
using Verso.Application.Libraries;
using Verso.Domain.Accounts;
using Verso.Domain.Libraries;

namespace Verso.Application.Tests;

public class LibraryUseCaseTests
{
    private readonly FakeLibraries _libraries = new();
    private readonly FakeUserAccounts _accounts = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeActivityLog _activity = new();
    private readonly FakeCurrentUser _admin = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero));

    private Task<LibrarySummary> CreateAsync(string? name) =>
        new CreateLibrary(_libraries, _admin, _activity, _unitOfWork, _time).HandleAsync(name, CancellationToken.None);

    private async Task<(Guid UserId, Library From, Library To)> UserInTwoLibrariesAsync()
    {
        var userId = await _accounts.CreateAsync("reader@example.com", "a-long-password-1", UserRole.Member, false, CancellationToken.None);
        var from = Library.Create("Home", _admin.UserId, _time.GetUtcNow());
        var to = Library.Create("Office", _admin.UserId, _time.GetUtcNow());
        _libraries.Add(from);
        _libraries.Add(to);
        _libraries.AddMembership(LibraryMembership.Create(userId, from.Id, _time.GetUtcNow()));
        return (userId, from, to);
    }

    private Task MoveAsync(Guid userId, Guid libraryId) =>
        new MoveUserToLibrary(_accounts, _libraries, _activity, _unitOfWork, _time).HandleAsync(userId, libraryId, CancellationToken.None);

    [Fact]
    public async Task Creating_a_library_saves_it_with_the_name_and_the_admin_as_owner()
    {
        var created = await CreateAsync("  Office ");

        Assert.Equal("Office", created.Name);
        Assert.Equal(_admin.UserId, Assert.Single(_libraries.All).OwnerUserId);
        Assert.Equal(1, _unitOfWork.Saves);
    }

    [Fact]
    public async Task A_library_name_is_required_and_unique_ignoring_case()
    {
        await CreateAsync("Office");

        await Assert.ThrowsAnyAsync<Exception>(() => CreateAsync(" "));
        var duplicate = await Assert.ThrowsAsync<ValidationFailedException>(() => CreateAsync("office"));
        Assert.Contains("name", duplicate.Errors.Keys);
    }

    [Fact]
    public async Task Moving_a_user_changes_their_membership()
    {
        var (userId, _, to) = await UserInTwoLibrariesAsync();

        await MoveAsync(userId, to.Id);

        Assert.Equal(to.Id, Assert.Single(_libraries.Memberships).LibraryId);
        Assert.Equal(1, _unitOfWork.Saves);
    }

    [Fact]
    public async Task Moving_a_user_to_the_library_they_are_in_changes_nothing()
    {
        var (userId, from, _) = await UserInTwoLibrariesAsync();

        await MoveAsync(userId, from.Id);

        Assert.Equal(from.Id, Assert.Single(_libraries.Memberships).LibraryId);
        Assert.Equal(0, _unitOfWork.Saves);
    }

    [Fact]
    public async Task Moving_an_unknown_user_or_to_an_unknown_library_is_not_found()
    {
        var (userId, _, to) = await UserInTwoLibrariesAsync();

        await Assert.ThrowsAsync<NotFoundException>(() => MoveAsync(Guid.NewGuid(), to.Id));
        await Assert.ThrowsAsync<NotFoundException>(() => MoveAsync(userId, Guid.NewGuid()));
    }

    private Task<LibrarySummary> RenameAsync(Guid libraryId, string? name) =>
        new RenameLibrary(_libraries, _activity, _unitOfWork).HandleAsync(libraryId, name, CancellationToken.None);

    [Fact]
    public async Task Renaming_a_library_saves_the_new_name_and_records_it()
    {
        var (_, from, _) = await UserInTwoLibrariesAsync();

        var renamed = await RenameAsync(from.Id, "  Family  ");

        Assert.Equal("Family", renamed.Name);
        Assert.Equal(1, renamed.Members);
        Assert.Equal("Family", from.Name);
        Assert.Equal(1, _unitOfWork.Saves);
        var record = Assert.Single(_activity.Records);
        Assert.Equal("Renamed the library 'Home' to 'Family'", record.Summary);
    }

    [Fact]
    public async Task A_library_can_change_only_the_capitalisation_of_its_own_name()
    {
        var (_, from, _) = await UserInTwoLibrariesAsync();

        var renamed = await RenameAsync(from.Id, "HOME");

        Assert.Equal("HOME", renamed.Name);
        Assert.Equal(1, _unitOfWork.Saves);
    }

    [Fact]
    public async Task Renaming_to_the_same_name_changes_nothing_and_writes_no_entry()
    {
        var (_, from, _) = await UserInTwoLibrariesAsync();

        await RenameAsync(from.Id, "Home");

        Assert.Equal(0, _unitOfWork.Saves);
        Assert.Empty(_activity.Records);
    }

    [Fact]
    public async Task A_new_name_must_be_present_and_not_used_by_another_library()
    {
        var (_, from, _) = await UserInTwoLibrariesAsync();

        await Assert.ThrowsAnyAsync<Exception>(() => RenameAsync(from.Id, " "));
        await Assert.ThrowsAnyAsync<Exception>(() => RenameAsync(from.Id, new string('x', 101)));
        var taken = await Assert.ThrowsAsync<ValidationFailedException>(() => RenameAsync(from.Id, "office"));
        Assert.Contains("name", taken.Errors.Keys);
        Assert.Equal(0, _unitOfWork.Saves);
        Assert.Empty(_activity.Records);
    }

    [Fact]
    public async Task Renaming_an_unknown_library_is_not_found()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => RenameAsync(Guid.NewGuid(), "Family"));
    }

    private Task DeleteAsync(Guid libraryId) =>
        new DeleteLibrary(_libraries, _activity, _unitOfWork).HandleAsync(libraryId, CancellationToken.None);

    [Fact]
    public async Task An_empty_library_is_deleted_and_the_deletion_is_recorded()
    {
        var (_, _, to) = await UserInTwoLibrariesAsync();

        await DeleteAsync(to.Id);

        Assert.DoesNotContain(_libraries.All, l => l.Id == to.Id);
        Assert.Equal(1, _unitOfWork.Saves);
        Assert.Equal("Deleted the library 'Office'", Assert.Single(_activity.Records).Summary);
    }

    [Fact]
    public async Task A_library_with_a_user_is_not_deleted()
    {
        var (_, from, _) = await UserInTwoLibrariesAsync();

        var error = await Assert.ThrowsAsync<ConflictException>(() => DeleteAsync(from.Id));

        Assert.Contains("1 user", error.Message);
        Assert.Contains(_libraries.All, l => l.Id == from.Id);
        Assert.Equal(0, _unitOfWork.Saves);
        Assert.Empty(_activity.Records);
    }

    [Fact]
    public async Task A_library_with_books_is_not_deleted_even_if_they_are_all_in_the_Trash()
    {
        var (_, _, to) = await UserInTwoLibrariesAsync();
        _libraries.Books[to.Id] = 2;

        var error = await Assert.ThrowsAsync<ConflictException>(() => DeleteAsync(to.Id));

        Assert.Contains("2 books", error.Message);
        Assert.Contains(_libraries.All, l => l.Id == to.Id);
        Assert.Empty(_activity.Records);
    }

    [Fact]
    public async Task Deleting_an_unknown_library_is_not_found()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => DeleteAsync(Guid.NewGuid()));
    }
}
