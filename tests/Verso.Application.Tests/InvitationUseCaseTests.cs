using Microsoft.Extensions.Time.Testing;
using Verso.Application.Accounts;
using Verso.Application.Common;
using Verso.Domain.Accounts;
using Verso.Domain.Common;

namespace Verso.Application.Tests;

public class InvitationUseCaseTests
{
    private readonly FakeInvitations _invitations = new();
    private readonly FakeUserAccounts _accounts = new();
    private readonly FakeLibraries _libraries = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeActivityLog _activity = new();
    private readonly FakeCurrentUser _admin = new();
    private readonly FakeCurrentLibraryOfUser _adminLibrary = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero));
    private readonly AppUrls _urls = new(new Uri("http://verso.local:8080"));

    private CreateInvitation Create() => new(_invitations, _accounts, _admin, _adminLibrary, _activity, _unitOfWork, _urls, _time);

    private AcceptInvitation Accept() => new(_invitations, _accounts, _libraries, _activity, _unitOfWork, _time);

    private async Task<string> InviteAsync(string email = "friend@example.com", UserRole role = UserRole.Member)
    {
        var created = await Create().HandleAsync(email, role, CancellationToken.None);
        return Uri.UnescapeDataString(new Uri(created.Link).Query.Split("token=")[1]);
    }

    [Fact]
    public async Task Creating_an_invitation_returns_a_link_to_the_spa_and_records_who_invited()
    {
        var created = await Create().HandleAsync("Friend@Example.com", UserRole.Member, CancellationToken.None);

        Assert.StartsWith("http://verso.local:8080/accept-invite?token=", created.Link);
        Assert.Equal("friend@example.com", created.Invitation.Email);
        Assert.Equal(InvitationStatus.Pending, created.Invitation.Status);
        Assert.Equal(_admin.UserId, Assert.Single(_invitations.All).InvitedByUserId);
    }

    [Fact]
    public async Task Inviting_an_email_that_has_an_account_is_rejected()
    {
        _accounts.Users.Add((Guid.CreateVersion7(), "friend@example.com", UserRole.Member, false));

        var ex = await Assert.ThrowsAsync<ValidationFailedException>(() => InviteAsync());

        Assert.True(ex.Errors.ContainsKey("email"));
        Assert.Empty(_invitations.All);
    }

    [Fact]
    public async Task Re_inviting_revokes_the_earlier_open_invitation()
    {
        await InviteAsync();
        await InviteAsync();

        var statuses = _invitations.All.Select(i => i.StatusAt(_time.GetUtcNow())).ToList();
        Assert.Equal([InvitationStatus.Revoked, InvitationStatus.Pending], statuses);
    }

    [Fact]
    public async Task Accepting_creates_the_account_and_a_library_and_uses_up_the_invitation()
    {
        var token = await InviteAsync(role: UserRole.Admin);

        var userId = await Accept().HandleAsync(token, "a-good-long-password", CancellationToken.None);

        var user = Assert.Single(_accounts.Users);
        Assert.Equal((userId, "friend@example.com", UserRole.Admin, false), user);
        // The new account joins the inviting admin's library; it does not get a library of its own.
        Assert.Empty(_libraries.All);
        var membership = Assert.Single(_libraries.Memberships);
        Assert.Equal(userId, membership.UserId);
        Assert.Equal(_adminLibrary.LibraryId, membership.LibraryId);
        Assert.Equal(InvitationStatus.Accepted, _invitations.All[0].StatusAt(_time.GetUtcNow()));
    }

    [Fact]
    public async Task A_token_cannot_be_used_twice()
    {
        var token = await InviteAsync();
        await Accept().HandleAsync(token, "a-good-long-password", CancellationToken.None);

        var ex = await Assert.ThrowsAsync<DomainRuleException>(() => Accept().HandleAsync(token, "a-good-long-password", CancellationToken.None));

        Assert.Equal("This invitation has already been used.", ex.Message);
        Assert.Single(_accounts.Users);
    }

    [Fact]
    public async Task An_expired_token_is_rejected()
    {
        var token = await InviteAsync();
        _time.Advance(Invitation.DefaultLifetime);

        var ex = await Assert.ThrowsAsync<DomainRuleException>(() => Accept().HandleAsync(token, "a-good-long-password", CancellationToken.None));

        Assert.Equal("This invitation has expired.", ex.Message);
        Assert.Empty(_accounts.Users);
    }

    [Fact]
    public async Task A_revoked_token_is_rejected()
    {
        var token = await InviteAsync();
        await new RevokeInvitation(_invitations, _activity, _unitOfWork, _time).HandleAsync(_invitations.All[0].Id, CancellationToken.None);

        await Assert.ThrowsAsync<DomainRuleException>(() => Accept().HandleAsync(token, "a-good-long-password", CancellationToken.None));
        Assert.Empty(_accounts.Users);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-token-that-was-issued")]
    public async Task An_unknown_token_is_not_found(string token)
    {
        await Assert.ThrowsAsync<NotFoundException>(() => new CheckInvitation(_invitations, _time).HandleAsync(token, CancellationToken.None));
    }

    [Fact]
    public async Task Checking_a_valid_token_shows_who_it_is_for()
    {
        var token = await InviteAsync();

        var preview = await new CheckInvitation(_invitations, _time).HandleAsync(token, CancellationToken.None);

        Assert.Equal(new InvitationPreview("friend@example.com", UserRole.Member), preview);
    }

    [Fact]
    public async Task Revoking_an_unknown_invitation_is_not_found()
    {
        await Assert.ThrowsAsync<NotFoundException>(() =>
            new RevokeInvitation(_invitations, _activity, _unitOfWork, _time).HandleAsync(Guid.CreateVersion7(), CancellationToken.None));
    }
}
