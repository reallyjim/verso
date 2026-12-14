namespace Verso.Domain.Accounts;

/// <summary>
/// The three roles in v1 (docs/SPEC.md 7), from least to most access. Stored and serialized by name.
/// A Viewer reads, a Member also changes data and exports, an Admin also manages users and invitations.
/// </summary>
public enum UserRole
{
    Viewer,
    Member,
    Admin,
}
