namespace Verso.Api.Auth;

/// <summary>Authorization policy names. See AuthSetup for what each one requires.</summary>
public static class Policies
{
    /// <summary>Signed in, even if a password change is still required. Only for me, logout and change-password.</summary>
    public const string SignedIn = "SignedIn";

    /// <summary>Signed in with role Admin and no pending password change.</summary>
    public const string Admin = "Admin";
}
