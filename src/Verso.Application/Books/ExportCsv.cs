using System.Globalization;
using System.Text;
using Verso.Domain.Catalog;

namespace Verso.Application.Books;

/// <summary>
/// Writes an export as CSV (docs/SPEC.md 13): one row per copy, edition fields flattened into columns, lists
/// (authors, tags, subjects) joined with "; ". Follows RFC 4180: fields with a comma, quote or line break are
/// quoted, quotes are doubled, and lines end in CRLF. The bytes are UTF-8 with a byte order mark, so
/// spreadsheet programs detect the encoding and show accents correctly.
/// </summary>
/// <remarks>
/// Text a spreadsheet would run as a formula (starting with =, +, -, @, tab or carriage return) gets a
/// leading apostrophe, so opening an export never runs a formula someone typed into a note ("CSV
/// injection"). The JSON export keeps the text exactly as stored.
/// </remarks>
public static class ExportCsv
{
    private static readonly (string Header, Func<ExportedCopy, string?> Value)[] Columns =
    [
        ("Title", c => Text(c.Edition.Title)),
        ("Subtitle", c => Text(c.Edition.Subtitle)),
        ("Authors", c => Text(Join(c.Edition.Authors.Select(Contributor)))),
        ("Unknown author", c => Bool(c.Edition.HasUnknownAuthor)),
        ("ISBN-13", c => Text(c.Edition.Isbn13)),
        ("ISBN-10", c => Text(c.Edition.Isbn10)),
        ("Edition statement", c => Text(c.Edition.EditionStatement)),
        ("Publisher", c => Text(c.Edition.Publisher)),
        ("Publication year", c => Number(c.Edition.PublicationYear)),
        ("Pages", c => Number(c.Edition.PageCount)),
        ("Language", c => Text(c.Edition.Language)),
        ("Format", c => c.Edition.Format?.ToString()),
        ("Subjects", c => Text(Join(c.Edition.Subjects))),
        ("Description", c => Text(c.Edition.Description)),
        ("Condition", c => c.Condition?.ToString()),
        ("Location", c => Text(c.Location)),
        ("Signed", c => Bool(c.IsSigned)),
        ("Signed notes", c => Text(c.SignedNotes)),
        ("First edition", c => Bool(c.IsFirstEdition)),
        ("Rare or collectible", c => Bool(c.IsRareCollectible)),
        ("Tags", c => Text(Join(c.Tags))),
        ("Date acquired", c => c.DateAcquired?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
        ("Purchase price", c => c.PurchasePrice?.Amount.ToString(CultureInfo.InvariantCulture)),
        ("Currency", c => c.PurchasePrice?.Currency),
        ("Acquisition source", c => Text(c.AcquisitionSource)),
        ("Reading status", c => c.ReadingStatus.ToString()),
        ("Rating", c => Number(c.PersonalRating)),
        ("Personal notes", c => Text(c.PersonalNotes)),
        ("Added", c => Timestamp(c.CreatedAt)),
        ("Updated", c => Timestamp(c.UpdatedAt)),
        ("Copy ID", c => c.Id.ToString()),
        ("Copy cover ID", c => c.UserCoverImageId?.ToString()),
        ("Signature image ID", c => c.SignatureImageId?.ToString()),
        ("Edition ID", c => c.Edition.Id.ToString()),
        ("Edition cover ID", c => c.Edition.CoverImageId?.ToString()),
        ("Edition source", c => c.Edition.Source.ToString()),
        ("Edition source key", c => Text(c.Edition.SourceKey)),
        ("Edition fetched", c => c.Edition.FetchedAt is { } at ? Timestamp(at) : null),
        ("Edition added", c => Timestamp(c.Edition.CreatedAt)),
        ("Edition updated", c => Timestamp(c.Edition.UpdatedAt)),
    ];

    /// <summary>The header names, in column order.</summary>
    public static IReadOnlyList<string> Headers { get; } = [.. Columns.Select(c => c.Header)];

    /// <summary>The file's bytes: the UTF-8 byte order mark, then the header row and one row per copy.</summary>
    public static byte[] Write(ExportDocument document)
    {
        var csv = new StringBuilder();
        AppendRow(csv, Headers);
        foreach (var copy in document.Copies)
        {
            AppendRow(csv, Columns.Select(column => column.Value(copy)));
        }

        var utf8WithBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
        return [.. utf8WithBom.GetPreamble(), .. utf8WithBom.GetBytes(csv.ToString())];
    }

    private static void AppendRow(StringBuilder csv, IEnumerable<string?> fields)
    {
        csv.AppendJoin(',', fields.Select(Escape));
        csv.Append("\r\n");
    }

    /// <summary>RFC 4180 quoting: only when needed, with quotes inside doubled.</summary>
    private static string Escape(string? value) =>
        value is null ? "" :
        value.AsSpan().IndexOfAny(",\"\r\n") >= 0 ? $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" :
        value;

    /// <summary>Free text: neutralized if a spreadsheet would read it as a formula.</summary>
    private static string? Text(string? value) =>
        value is { Length: > 0 } && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ? "'" + value : value;

    private static string Contributor(ContributorDto contributor) =>
        contributor.Role == ContributorRole.Author ? contributor.Name : $"{contributor.Name} ({contributor.Role})";

    private static string? Join(IEnumerable<string> values)
    {
        var joined = string.Join("; ", values);
        return joined.Length == 0 ? null : joined;
    }

    private static string Bool(bool value) => value ? "true" : "false";

    private static string? Number(int? value) => value?.ToString(CultureInfo.InvariantCulture);

    /// <summary>ISO 8601 in UTC, e.g. 2026-12-07T09:30:00Z.</summary>
    private static string Timestamp(DateTimeOffset value) =>
        value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
}
