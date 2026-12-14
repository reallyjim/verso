namespace Verso.Api.Auth;

/// <summary>Authorization policy names. See AuthSetup for what each one requires.</summary>
public static class Policies
{
    /// <summary>Signed in, even if a password change is still required. Only for me, logout and change-password.</summary>
    public const string SignedIn = "SignedIn";

    /// <summary>Signed in with role Member or Admin and no pending password change. Every endpoint that changes data, looks up an ISBN or exports.</summary>
    public const string CanEdit = "CanEdit";

    /// <summary>Signed in with role Admin and no pending password change. Everything under /api/admin.</summary>
    public const string CanAdmin = "CanAdmin";
}
