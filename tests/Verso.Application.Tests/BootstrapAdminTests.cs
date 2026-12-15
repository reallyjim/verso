using Microsoft.Extensions.Time.Testing;
using Verso.Application.Accounts;
using Verso.Domain.Accounts;

namespace Verso.Application.Tests;

public class BootstrapAdminTests
{
    private readonly FakeUserAccounts _accounts = new();
    private readonly FakeLibraries _libraries = new();
    private readonly FakeActivityLog _activity = new();

    private BootstrapAdmin Bootstrap() => new(_accounts, _libraries, _activity, new FakeUnitOfWork(), new FakeTimeProvider());

    [Fact]
    public async Task Creates_an_admin_who_must_change_the_password_and_gives_them_a_library()
    {
        var outcome = await Bootstrap().HandleAsync(" Admin@Example.com ", "initial-password-123", CancellationToken.None);

        Assert.Equal(BootstrapOutcome.AdminCreated, outcome);
        var admin = Assert.Single(_accounts.Users);
        Assert.Equal(("admin@example.com", UserRole.Admin, true), (admin.Email, admin.Role, admin.MustChangePassword));
        var library = Assert.Single(_libraries.All);
        Assert.Equal(admin.Id, library.OwnerUserId);
        Assert.Equal(library.Id, Assert.Single(_libraries.Memberships).LibraryId);
        Assert.True(_accounts.RolesEnsured);
    }

    [Fact]
    public async Task Does_nothing_once_users_exist_even_without_the_variables()
    {
        _accounts.Users.Add((Guid.CreateVersion7(), "someone@example.com", UserRole.Admin, false));

        var outcome = await Bootstrap().HandleAsync(null, null, CancellationToken.None);

        Assert.Equal(BootstrapOutcome.Skipped, outcome);
        Assert.Single(_accounts.Users);
        Assert.True(_accounts.RolesEnsured);
    }

    [Theory]
    [InlineData(null, "initial-password-123")]
    [InlineData("admin@example.com", null)]
    [InlineData(" ", " ")]
    public async Task First_run_requires_both_variables(string? email, string? password)
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Bootstrap().HandleAsync(email, password, CancellationToken.None));

        Assert.Contains("ADMIN_EMAIL and ADMIN_INITIAL_PASSWORD are required", ex.Message);
        Assert.Empty(_accounts.Users);
    }

    [Fact]
    public async Task A_password_that_fails_the_policy_is_reported_without_the_password()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Bootstrap().HandleAsync("admin@example.com", "short-pw", CancellationToken.None));

        Assert.Contains("ADMIN_INITIAL_PASSWORD does not meet the password policy", ex.Message);
        Assert.DoesNotContain("short-pw", ex.Message);
    }
}
