namespace Verso.Application.Libraries;

/// <summary>
/// The library the current request works in. Library-scoped data (copies, tags) is filtered to this
/// library automatically (docs/SPEC.md 6). Resolved per request from the signed-in user; null when there
/// is none, in which case no library-scoped data is visible at all.
/// </summary>
public interface ICurrentLibrary
{
    Guid? LibraryId { get; }
}

/// <summary>A fixed library, for tests, tools and requests that have no signed-in user (null).</summary>
public sealed class FixedCurrentLibrary(Guid? libraryId) : ICurrentLibrary
{
    public Guid? LibraryId { get; } = libraryId;
}
