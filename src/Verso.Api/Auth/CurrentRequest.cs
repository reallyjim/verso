using System.Security.Claims;
using Verso.Application.Accounts;
using Verso.Application.Libraries;
using Verso.Infrastructure.Identity;

namespace Verso.Api.Auth;

/// <summary>The signed-in user's library, read from the sign-in cookie's claims. Null when nobody is signed in.</summary>
public sealed class HttpCurrentLibrary(IHttpContextAccessor accessor) : ICurrentLibrary
{
    public Guid? LibraryId =>
        Guid.TryParse(accessor.HttpContext?.User.FindFirstValue(VersoClaims.LibraryId), out var id) ? id : null;
}

public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public Guid UserId =>
        Guid.TryParse(accessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? id
            : throw new InvalidOperationException("No user is signed in.");
}
