namespace Verso.Domain.Accounts;

/// <summary>The two roles in v1 (docs/SPEC.md 7). Stored and serialized by name.</summary>
public enum UserRole
{
    Member,
    Admin,
}
