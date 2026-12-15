using Verso.Domain.Common;

namespace Verso.Domain.Activity;

/// <summary>
/// One changed field of an edit. <see cref="Old"/> and <see cref="New"/> are filled only for short fields;
/// for long text (notes, descriptions) they stay null and the entry says only that the field changed
/// (docs/SPEC.md 12.9: the text of long fields is never stored).
/// </summary>
public sealed record FieldChange(string Field, string? Old, string? New)
{
    /// <summary>The longest value kept. Anything longer is cut, because the log is a record of what changed, not a copy of the data.</summary>
    public const int MaxValueLength = 100;

    /// <summary>A change with its values, cut to <see cref="MaxValueLength"/>.</summary>
    public static FieldChange WithValues(string field, string? oldValue, string? newValue) =>
        new(field, Clip(oldValue), Clip(newValue));

    /// <summary>A change to a long field: only the fact that it changed is recorded.</summary>
    public static FieldChange NameOnly(string field) => new(field, null, null);

    private static string? Clip(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null
            : trimmed.Length <= MaxValueLength ? trimmed
            : trimmed[..(MaxValueLength - 1)] + "…";
    }
}

/// <summary>The structured part of an entry, kept as JSON (the "details" column).</summary>
public sealed record ActivityDetails
{
    public IReadOnlyList<FieldChange> Changes { get; init; } = [];

    /// <summary>How many things the event touched: copies in a bulk add, rows in an export, entries removed by the retention job.</summary>
    public int? Count { get; init; }

    /// <summary>The export format ("Json" or "Csv").</summary>
    public string? Format { get; init; }

    public static ActivityDetails OfChanges(IReadOnlyList<FieldChange> changes) => new() { Changes = changes };

    public static ActivityDetails OfCount(int count) => new() { Count = count };
}
