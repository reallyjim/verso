using Verso.Domain.Accounts;
using Verso.Domain.Common;

namespace Verso.Domain.Tests;

public class InvitationTests
{
    private static readonly Guid AdminId = Guid.CreateVersion7();
    private static readonly Guid LibraryId = Guid.CreateVersion7();

    private static (Invitation Invitation, string Token) Create(string email = "Friend@Example.com") =>
        Invitation.Create(email, UserRole.Member, AdminId, LibraryId, TestData.Now);

    [Fact]
    public void Stores_only_a_hash_of_a_random_url_safe_token()
    {
        var (invitation, token) = Create();
        var (_, other) = Create();

        Assert.NotEqual(token, other);
        Assert.Matches("^[A-Za-z0-9_-]{43}$", token);
        Assert.Equal(Invitation.HashToken(token), invitation.TokenHash);
        Assert.DoesNotContain(token, invitation.TokenHash, StringComparison.Ordinal);
        Assert.Equal(64, invitation.TokenHash.Length);
    }

    [Fact]
    public void Normalizes_the_email_and_expires_after_seven_days_by_default()
    {
        var (invitation, _) = Create(" Friend@Example.com ");

        Assert.Equal("friend@example.com", invitation.Email);
        Assert.Equal(TestData.Now.AddDays(7), invitation.ExpiresAt);
        Assert.Equal(InvitationStatus.Pending, invitation.StatusAt(TestData.Now));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-an-email")]
    [InlineData("Friend <friend@example.com>")]
    public void Rejects_invalid_email_addresses(string email)
    {
        var ex = Assert.Throws<DomainRuleException>(() => Create(email));
        Assert.Equal("email", ex.Field);
    }

    [Fact]
    public void Expires_at_the_expiry_time()
    {
        var (invitation, _) = Create();

        Assert.Equal(InvitationStatus.Pending, invitation.StatusAt(invitation.ExpiresAt.AddTicks(-1)));
        Assert.Equal(InvitationStatus.Expired, invitation.StatusAt(invitation.ExpiresAt));
        Assert.Throws<DomainRuleException>(() => invitation.Accept(Guid.CreateVersion7(), invitation.ExpiresAt));
    }

    [Fact]
    public void Can_be_accepted_once()
    {
        var (invitation, _) = Create();
        var userId = Guid.CreateVersion7();

        invitation.Accept(userId, TestData.Now);

        Assert.Equal(InvitationStatus.Accepted, invitation.StatusAt(TestData.Now));
        Assert.Equal(userId, invitation.AcceptedUserId);
        var ex = Assert.Throws<DomainRuleException>(() => invitation.Accept(Guid.CreateVersion7(), TestData.Now));
        Assert.Equal("This invitation has already been used.", ex.Message);
    }

    [Fact]
    public void A_revoked_invitation_cannot_be_accepted()
    {
        var (invitation, _) = Create();

        invitation.Revoke(TestData.Now);
        invitation.Revoke(TestData.Now.AddHours(1)); // harmless, keeps the first time

        Assert.Equal(TestData.Now, invitation.RevokedAt);
        Assert.Equal(InvitationStatus.Revoked, invitation.StatusAt(TestData.Now));
        Assert.Throws<DomainRuleException>(() => invitation.Accept(Guid.CreateVersion7(), TestData.Now));
    }

    [Fact]
    public void An_accepted_invitation_cannot_be_revoked()
    {
        var (invitation, _) = Create();
        invitation.Accept(Guid.CreateVersion7(), TestData.Now);

        Assert.Throws<DomainRuleException>(() => invitation.Revoke(TestData.Now));
    }
}
