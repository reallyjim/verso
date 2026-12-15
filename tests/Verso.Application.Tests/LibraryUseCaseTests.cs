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
}
