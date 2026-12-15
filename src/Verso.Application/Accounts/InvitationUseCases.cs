using Verso.Application.Activity;
using Verso.Application.Common;
using Verso.Application.Libraries;
using Verso.Domain.Accounts;
using Verso.Domain.Activity;
using Verso.Domain.Libraries;

namespace Verso.Application.Accounts;

/// <summary>Where the SPA is served, used to build invitation links (APP_BASE_URL).</summary>
public sealed record AppUrls(Uri BaseUrl)
{
    public string AcceptInviteLink(string token) =>
        new Uri(BaseUrl, $"/accept-invite?token={Uri.EscapeDataString(token)}").ToString();
}

public sealed record InvitationSummary(
    Guid Id, string Email, UserRole Role, InvitationStatus Status, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);

/// <summary>The link contains the token, so it is only ever shown once, to the admin who created it.</summary>
public sealed record CreatedInvitation(InvitationSummary Invitation, string Link);

public sealed record InvitationPreview(string Email, UserRole Role);

internal static class InvitationMapping
{
    public static InvitationSummary ToSummary(this Invitation i, DateTimeOffset now) =>
        new(i.Id, i.Email, i.Role, i.StatusAt(now), i.CreatedAt, i.ExpiresAt);
}

/// <summary>An admin invites someone by email. Any earlier open invitation for that email is revoked.</summary>
public sealed class CreateInvitation(
    IInvitationRepository invitations, IUserAccounts accounts, ICurrentUser currentUser, ICurrentLibrary currentLibrary,
    IActivityLog activity, IUnitOfWork unitOfWork, AppUrls urls, TimeProvider time)
{
    public async Task<CreatedInvitation> HandleAsync(string email, UserRole role, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var (invitation, token) = Invitation.Create(
            email, role, currentUser.UserId,
            currentLibrary.LibraryId ?? throw new InvalidOperationException("The inviting admin has no library."), now);

        if (await accounts.EmailInUseAsync(invitation.Email, cancellationToken))
        {
            throw ValidationFailedException.For("email", "Someone with this email address already has an account.");
        }

        foreach (var open in await invitations.ListOpenForEmailAsync(invitation.Email, cancellationToken))
        {
            open.Revoke(now);
        }

        invitations.Add(invitation);
        // The summary names the address and role, never the token or the link.
        await activity.RecordAsync(
            new ActivityRecord(ActivityAction.InvitationCreated, ActivityEntityType.Invitation, invitation.Id,
                $"Invited {invitation.Email} as {role}"), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new CreatedInvitation(invitation.ToSummary(now), urls.AcceptInviteLink(token));
    }
}

public sealed class ListInvitations(IInvitationRepository invitations, TimeProvider time)
{
    public async Task<PagedResult<InvitationSummary>> HandleAsync(Paging paging, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var (items, total) = await invitations.ListAsync(paging, cancellationToken);
        return new PagedResult<InvitationSummary>(items.Select(i => i.ToSummary(now)).ToList(), total, paging.Page, paging.PageSize);
    }
}

public sealed class RevokeInvitation(IInvitationRepository invitations, IActivityLog activity, IUnitOfWork unitOfWork, TimeProvider time)
{
    public async Task HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        var invitation = await invitations.FindByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException("Invitation not found.");
        invitation.Revoke(time.GetUtcNow());
        await activity.RecordAsync(
            new ActivityRecord(ActivityAction.InvitationRevoked, ActivityEntityType.Invitation, invitation.Id,
                $"Revoked the invitation for {invitation.Email}"), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>Checks a token from an invitation link before the invitee chooses a password.</summary>
public sealed class CheckInvitation(IInvitationRepository invitations, TimeProvider time)
{
    public async Task<InvitationPreview> HandleAsync(string token, CancellationToken cancellationToken)
    {
        var invitation = await FindAsync(invitations, token, cancellationToken);
        invitation.EnsurePending(time.GetUtcNow());
        return new InvitationPreview(invitation.Email, invitation.Role);
    }

    internal static async Task<Invitation> FindAsync(IInvitationRepository invitations, string token, CancellationToken cancellationToken) =>
        string.IsNullOrWhiteSpace(token)
            ? throw new NotFoundException("This invitation link is not valid.")
            : await invitations.FindByTokenHashAsync(Invitation.HashToken(token.Trim()), cancellationToken)
              ?? throw new NotFoundException("This invitation link is not valid.");
}

/// <summary>
/// The invitee sets a password. Creates the account, adds it to the invitation's library, and marks the invitation used,
/// all in one transaction. Returns the new user's ID.
/// </summary>
public sealed class AcceptInvitation(
    IInvitationRepository invitations, IUserAccounts accounts, ILibraryRepository libraries, IActivityLog activity,
    IUnitOfWork unitOfWork, TimeProvider time)
{
    public Task<Guid> HandleAsync(string token, string password, CancellationToken cancellationToken) =>
        unitOfWork.InTransactionAsync(async ct =>
        {
            var now = time.GetUtcNow();
            var invitation = await CheckInvitation.FindAsync(invitations, token, ct);
            invitation.EnsurePending(now);

            if (await accounts.EmailInUseAsync(invitation.Email, ct))
            {
                throw new ConflictException("An account with this email address already exists.");
            }

            var userId = await accounts.CreateAsync(invitation.Email, password, invitation.Role, mustChangePassword: false, ct);
            libraries.AddMembership(LibraryMembership.Create(userId, invitation.LibraryId, now));
            invitation.Accept(userId, now);
            // The invitee has no session yet, so the entry names them explicitly, in the library they joined.
            await activity.RecordAsync(
                new ActivityRecord(ActivityAction.InvitationAccepted, ActivityEntityType.Invitation, invitation.Id,
                    $"{invitation.Email} accepted their invitation")
                {
                    LibraryId = invitation.LibraryId,
                    Actor = ActivityActor.User(userId),
                }, ct);
            await unitOfWork.SaveChangesAsync(ct);
            return userId;
        }, cancellationToken);
}
