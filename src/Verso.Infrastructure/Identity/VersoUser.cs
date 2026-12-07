using Microsoft.AspNetCore.Identity;

namespace Verso.Infrastructure.Identity;

/// <summary>An ASP.NET Core Identity account. The email address is also the user name.</summary>
public sealed class VersoUser : IdentityUser<Guid>
{
    /// <summary>Set for the bootstrap admin; the user must choose a new password before using the app.</summary>
    public bool MustChangePassword { get; set; }

    /// <summary>When an admin disabled the account; a disabled user cannot sign in.</summary>
    public DateTimeOffset? DisabledAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Claim types Verso adds to the sign-in cookie.</summary>
public static class VersoClaims
{
    public const string LibraryId = "verso:library_id";
    public const string MustChangePassword = "verso:must_change_password";

    /// <summary>When the user signed in with a password; used to cap a session's total lifetime.</summary>
    public const string SignedInAt = "verso:signed_in_at";
}
