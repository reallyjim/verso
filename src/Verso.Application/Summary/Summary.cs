using Verso.Domain.Catalog;

namespace Verso.Application.Summary;

/// <summary>An edition in the oldest/newest lists, linking to its earliest-added copy in the library.</summary>
public sealed record SummaryEdition(
    Guid EditionId,
    Guid CopyId,
    string Title,
    string? Author,
    int Year,
    Guid? CoverImageId);

/// <summary>A person with Role = Author, ranked by the library's copies of their books.</summary>
public sealed record SummaryAuthor(Guid PersonId, string Name, int Copies, int Editions);

/// <summary>
/// Copies per decade of publication year. The "before 1900" bucket has <see cref="IsBefore1900"/> set and a
/// nominal <see cref="DecadeStart"/> of 1800; clients use the flag, not that number.
/// </summary>
public sealed record SummaryEra(int DecadeStart, int Copies, bool IsBefore1900);

public sealed record SummaryFormat(BookFormat Format, int Copies);

/// <summary>A signed copy, with the first line of its signature note when it has one.</summary>
public sealed record SummarySignedCopy(
    Guid CopyId,
    string Title,
    string? Author,
    Guid? CoverImageId,
    string? SignedNotesFirstLine);

public sealed record SummarySigned(int Count, IReadOnlyList<SummarySignedCopy> Recent);

/// <summary>Everything the Summary page shows, in one response (docs/SPEC.md 12.6).</summary>
public sealed record SummaryDto(
    int TotalCopies,
    int EditionsTotal,
    int EditionsWithYear,
    IReadOnlyList<SummaryEdition> Oldest,
    IReadOnlyList<SummaryEdition> Newest,
    IReadOnlyList<SummaryAuthor> Authors,
    IReadOnlyList<SummaryEra> Eras,
    IReadOnlyList<SummaryFormat> Formats,
    SummarySigned Signed);

/// <summary>The raw aggregates, as the database computes them. <see cref="GetSummary"/> shapes them.</summary>
public sealed record SummaryData(
    int TotalCopies,
    int EditionsTotal,
    int EditionsWithYear,
    IReadOnlyList<SummaryEdition> Oldest,
    IReadOnlyList<SummaryEdition> Newest,
    IReadOnlyList<SummaryAuthor> Authors,
    IReadOnlyDictionary<int, int> CopiesByDecade,
    IReadOnlyList<SummaryFormat> Formats,
    int SignedCount,
    IReadOnlyList<SummarySignedCopy> RecentSigned);

/// <summary>Read-only aggregates over the current library's copies; the library filter applies to every query.</summary>
public interface ISummaryRepository
{
    Task<SummaryData> GetAsync(CancellationToken cancellationToken);
}

public sealed class GetSummary(ISummaryRepository summary)
{
    /// <summary>The first year that gets a decade of its own; earlier books share one bucket.</summary>
    public const int FirstDecade = 1900;

    public async Task<SummaryDto> HandleAsync(CancellationToken cancellationToken)
    {
        var data = await summary.GetAsync(cancellationToken);
        return new SummaryDto(
            data.TotalCopies,
            data.EditionsTotal,
            data.EditionsWithYear,
            data.Oldest,
            data.Newest,
            data.Authors,
            BuildEras(data.CopiesByDecade),
            data.Formats,
            new SummarySigned(data.SignedCount, data.RecentSigned));
    }

    /// <summary>
    /// "Before 1900" first (when any book is older), then every decade from 1900 to the last one with a
    /// book, empty decades as zero so gaps show.
    /// </summary>
    public static IReadOnlyList<SummaryEra> BuildEras(IReadOnlyDictionary<int, int> copiesByDecade)
    {
        var eras = new List<SummaryEra>();
        var before = copiesByDecade.Where(d => d.Key < FirstDecade).Sum(d => d.Value);
        if (before > 0)
        {
            eras.Add(new SummaryEra(1800, before, IsBefore1900: true));
        }

        var modern = copiesByDecade.Where(d => d.Key >= FirstDecade).ToList();
        if (modern.Count > 0)
        {
            var first = modern.Min(d => d.Key);
            var last = modern.Max(d => d.Key);
            for (var decade = first; decade <= last; decade += 10)
            {
                eras.Add(new SummaryEra(decade, copiesByDecade.GetValueOrDefault(decade), IsBefore1900: false));
            }
        }

        return eras;
    }
}
