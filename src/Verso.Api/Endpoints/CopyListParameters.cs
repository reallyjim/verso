using Microsoft.AspNetCore.Mvc;
using Verso.Application.Books;
using Verso.Domain.Catalog;
using Verso.Domain.Libraries;

namespace Verso.Api.Endpoints;

/// <summary>
/// The query string of <c>GET /api/copies</c> (docs/SPEC.md 9 and 11.1), bound with [AsParameters]. Every
/// parameter is optional; names are spelled out so the OpenAPI document, and so the generated client, uses
/// the same short names the browser's URL does. Export takes the same filter parameters.
/// </summary>
public sealed class CopyListParameters
{
    /// <summary>Search text: title, subtitle, author, ISBN (exact or prefix), publisher, tags and personal notes.</summary>
    [FromQuery(Name = "q")] public string? Q { get; init; }

    /// <summary>An author's or other contributor's name, as listed by /api/facets (case is ignored).</summary>
    [FromQuery(Name = "author")] public string? Author { get; init; }

    /// <summary>A tag name (case is ignored).</summary>
    [FromQuery(Name = "tag")] public string? Tag { get; init; }

    [FromQuery(Name = "format")] public BookFormat? Format { get; init; }

    [FromQuery(Name = "condition")] public CopyCondition? Condition { get; init; }

    [FromQuery(Name = "readingStatus")] public ReadingStatus? ReadingStatus { get; init; }

    [FromQuery(Name = "signed")] public bool? Signed { get; init; }

    [FromQuery(Name = "firstEdition")] public bool? FirstEdition { get; init; }

    [FromQuery(Name = "rare")] public bool? Rare { get; init; }

    /// <summary>Where the copy is kept (case is ignored).</summary>
    [FromQuery(Name = "location")] public string? Location { get; init; }

    [FromQuery(Name = "yearFrom")] public int? YearFrom { get; init; }

    [FromQuery(Name = "yearTo")] public int? YearTo { get; init; }

    [FromQuery(Name = "acquiredFrom")] public DateOnly? AcquiredFrom { get; init; }

    [FromQuery(Name = "acquiredTo")] public DateOnly? AcquiredTo { get; init; }

    /// <summary>Default: Relevance when searching, otherwise DateAdded.</summary>
    [FromQuery(Name = "sort")] public CopySort? Sort { get; init; }

    /// <summary>Default: Asc for Title and Author, Desc for the rest.</summary>
    [FromQuery(Name = "dir")] public SortDirection? Dir { get; init; }

    public CopyListQuery ToQuery() => new(
        Q, Author, Tag, Format, Condition, ReadingStatus, Signed, FirstEdition, Rare, Location,
        YearFrom, YearTo, AcquiredFrom, AcquiredTo, Sort, Dir);
}
