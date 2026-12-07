using Verso.Application.Common;
using Verso.Domain.Accounts;

namespace Verso.Application.Accounts;

public interface IInvitationRepository
{
    void Add(Invitation invitation);

    Task<Invitation?> FindByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<Invitation?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken);

    /// <summary>Invitations for this (normalized) email that have not been accepted or revoked.</summary>
    Task<IReadOnlyList<Invitation>> ListOpenForEmailAsync(string email, CancellationToken cancellationToken);

    /// <summary>Newest first.</summary>
    Task<(IReadOnlyList<Invitation> Items, int Total)> ListAsync(Paging paging, CancellationToken cancellationToken);
}
