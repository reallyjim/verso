namespace Verso.Domain.Common;

internal static class Text
{
    /// <summary>Lower-cases and collapses runs of whitespace, for case-insensitive matching and de-duplication.</summary>
    public static string Normalize(string value) =>
        string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
}
