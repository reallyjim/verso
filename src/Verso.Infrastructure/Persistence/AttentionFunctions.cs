namespace Verso.Infrastructure.Persistence;

/// <summary>
/// Postgres functions that EF Core translates calls to (registered in <see cref="VersoDbContext"/>). The C#
/// bodies never run: using them outside a query throws.
/// </summary>
public static class AttentionFunctions
{
    /// <summary>
    /// <c>verso_match_key</c> (created by the AttentionMatchKey migration): lower-case, only letters and
    /// digits, and for titles with a leading "The" dropped, so "The Hobbit" and "hobbit!" match
    /// (docs/SPEC.md 12.7, possible duplicates).
    /// </summary>
    public static string MatchKey(string? text, bool dropLeadingThe) =>
        throw new NotSupportedException("MatchKey can only be used inside a database query.");
}
