using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Verso.Domain.Common;

namespace Verso.Domain.Accounts;

public enum InvitationStatus
{
    Pending,
    Accepted,
    Revoked,
    Expired,
}

/// <summary>
/// An admin's invitation for one person to create an account (docs/SPEC.md 7). The token in the link is
/// random, single-use and expiring; only its SHA-256 hash is stored, so a database leak cannot be used to
/// accept invitations.
/// </summary>
public sealed class Invitation
{
    public const int EmailMaxLength = 256;
    public static readonly TimeSpan DefaultLifetime = TimeSpan.FromDays(7);

    private Invitation()
    {
        // For EF Core.
        Email = null!;
        TokenHash = null!;
    }

    public Guid Id { get; private set; }

    /// <summary>Lower-cased; the account created from this invitation uses this address.</summary>
    public string Email { get; private set; }

    /// <summary>Hex-encoded SHA-256 of the token. The token itself is never stored.</summary>
    public string TokenHash { get; private set; }

    public UserRole Role { get; private set; }

    public Guid InvitedByUserId { get; private set; }

    /// <summary>The library the new account joins: the inviting admin's library when the invitation was made.</summary>
    public Guid LibraryId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? AcceptedAt { get; private set; }

    public Guid? AcceptedUserId { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    /// <summary>
    /// Creates an invitation and returns the token to put in the link. The token is only available here;
    /// it cannot be recovered later.
    /// </summary>
    public static (Invitation Invitation, string Token) Create(
        string email, UserRole role, Guid invitedByUserId, Guid libraryId, DateTimeOffset now, TimeSpan? lifetime = null)
    {
        // 32 random bytes = 256 bits, URL-safe base64 so it can go in a query string as is.
        var token = Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var invitation = new Invitation
        {
            Id = Guid.CreateVersion7(now),
            Email = NormalizeEmail(email),
            TokenHash = HashToken(token),
            Role = role,
            InvitedByUserId = invitedByUserId,
            LibraryId = libraryId,
            CreatedAt = now,
            ExpiresAt = now + (lifetime ?? DefaultLifetime),
        };
        return (invitation, token);
    }

    public InvitationStatus StatusAt(DateTimeOffset now) =>
        AcceptedAt is not null ? InvitationStatus.Accepted
        : RevokedAt is not null ? InvitationStatus.Revoked
        : now >= ExpiresAt ? InvitationStatus.Expired
        : InvitationStatus.Pending;

    /// <summary>Marks the invitation used by the new account. Fails unless it is still pending.</summary>
    public void Accept(Guid userId, DateTimeOffset now)
    {
        EnsurePending(now);
        AcceptedAt = now;
        AcceptedUserId = userId;
    }

    /// <summary>Withdraws a pending invitation. Revoking twice is harmless; an accepted one cannot be revoked.</summary>
    public void Revoke(DateTimeOffset now)
    {
        if (AcceptedAt is not null)
        {
            throw new DomainRuleException("invitation", "This invitation has already been accepted.");
        }

        RevokedAt ??= now;
    }

    public void EnsurePending(DateTimeOffset now)
    {
        var status = StatusAt(now);
        if (status != InvitationStatus.Pending)
        {
            throw new DomainRuleException("token", status switch
            {
                InvitationStatus.Accepted => "This invitation has already been used.",
                InvitationStatus.Revoked => "This invitation has been revoked.",
                _ => "This invitation has expired.",
            });
        }
    }

    public static string HashToken(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public static string NormalizeEmail(string? email)
    {
        var trimmed = email?.Trim() ?? "";
        if (trimmed.Length is 0 or > EmailMaxLength
            || !MailAddress.TryCreate(trimmed, out var address)
            || address.Address != trimmed)
        {
            throw new DomainRuleException("email", "Enter a valid email address.");
        }

        return trimmed.ToLowerInvariant();
    }

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
