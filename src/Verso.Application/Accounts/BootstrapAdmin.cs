using Verso.Application.Activity;
using Verso.Application.Common;
using Verso.Application.Libraries;
using Verso.Domain.Accounts;
using Verso.Domain.Activity;
using Verso.Domain.Libraries;

namespace Verso.Application.Accounts;

public enum BootstrapOutcome
{
    /// <summary>Users already exist; ADMIN_EMAIL and ADMIN_INITIAL_PASSWORD were ignored.</summary>
    Skipped,
    AdminCreated,
}

/// <summary>
/// First-run setup (docs/SPEC.md 7): when no users exist, creates an Admin from ADMIN_EMAIL and
/// ADMIN_INITIAL_PASSWORD, who must change the password at first sign-in. Ensures the roles exist on every run.
/// </summary>
public sealed class BootstrapAdmin(
    IUserAccounts accounts, ILibraryRepository libraries, IActivityLog activity, IUnitOfWork unitOfWork, TimeProvider time)
{
    public async Task<BootstrapOutcome> HandleAsync(string? email, string? password, CancellationToken cancellationToken)
    {
        await accounts.EnsureRolesExistAsync(cancellationToken);
        if (await accounts.AnyUsersAsync(cancellationToken))
        {
            return BootstrapOutcome.Skipped;
        }

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException(
                "Configuration error: no users exist yet, so ADMIN_EMAIL and ADMIN_INITIAL_PASSWORD are required to create the first admin. See .env.example.");
        }

        return await unitOfWork.InTransactionAsync(async ct =>
        {
            Guid userId;
            try
            {
                userId = await accounts.CreateAsync(Invitation.NormalizeEmail(email), password, UserRole.Admin, mustChangePassword: true, ct);
            }
            catch (ValidationFailedException ex)
            {
                // The messages describe the policy (e.g. minimum length), never the password itself.
                throw new InvalidOperationException(
                    "Configuration error: ADMIN_INITIAL_PASSWORD does not meet the password policy: "
                    + string.Join(" ", ex.Errors.SelectMany(e => e.Value)), ex);
            }

            var now = time.GetUtcNow();
            var library = Library.Create("My library", userId, now);
            libraries.Add(library);
            libraries.AddMembership(LibraryMembership.Create(userId, library.Id, now));
            // Nobody is signed in at first start, so this is a System entry (docs/SPEC.md 12.9).
            await activity.RecordAsync(
                new ActivityRecord(ActivityAction.AdminBootstrapped, ActivityEntityType.User, userId,
                    $"Created the first admin, {Invitation.NormalizeEmail(email)}")
                {
                    LibraryId = library.Id,
                    Actor = ActivityActor.System,
                }, ct);
            await unitOfWork.SaveChangesAsync(ct);
            return BootstrapOutcome.AdminCreated;
        }, cancellationToken);
    }
}
