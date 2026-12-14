using Microsoft.EntityFrameworkCore;
using Verso.Application.Summary;
using Verso.Domain.Catalog;

namespace Verso.Infrastructure.Persistence.Repositories;

/// <summary>
/// The Summary page's aggregates (docs/SPEC.md 12.6), computed in Postgres with GROUP BY. Every query starts from
/// <c>db.Copies</c>, which passes through the library query filter, so only the current library is counted.
/// </summary>
internal sealed class SummaryRepository(VersoDbContext db) : ISummaryRepository
{
    private const int ListSize = 5;
    private const int AuthorCount = 10;
    private const int SignedListSize = 6;

    public async Task<SummaryData> GetAsync(CancellationToken cancellationToken)
    {
        var owned = db.Copies.Join(db.Editions, c => c.EditionId, e => e.Id, (c, e) => new { Copy = c, Edition = e });

        var totalCopies = await db.Copies.CountAsync(cancellationToken);
        if (totalCopies == 0)
        {
            return new SummaryData(0, 0, 0, [], [], [], new Dictionary<int, int>(), [], 0, []);
        }

        var editionsTotal = await db.Copies.Select(c => c.EditionId).Distinct().CountAsync(cancellationToken);
        var withYear = owned.Where(x => x.Edition.PublicationYear != null);
        var editionsWithYear = await withYear.Select(x => x.Edition.Id).Distinct().CountAsync(cancellationToken);

        // One row per edition, however many copies the library has of it. Ties on the year go to the title.
        var years = withYear
            .GroupBy(x => new { x.Edition.Id, x.Edition.Title, Year = x.Edition.PublicationYear!.Value })
            .Select(g => new { EditionId = g.Key.Id, g.Key.Title, g.Key.Year });
        var oldest = await years.OrderBy(e => e.Year).ThenBy(e => e.Title).Take(ListSize).ToListAsync(cancellationToken);
        var newest = await years.OrderByDescending(e => e.Year).ThenBy(e => e.Title).Take(ListSize).ToListAsync(cancellationToken);

        var ids = oldest.Concat(newest).Select(e => e.EditionId).Distinct().ToList();
        // The earliest-added copy of each edition is the one the row links to.
        var copiesOfListed = await db.Copies
            .Where(c => ids.Contains(c.EditionId))
            .Select(c => new { c.Id, c.EditionId, c.CreatedAt, c.UserCoverImageId })
            .ToListAsync(cancellationToken);
        var firstCopy = copiesOfListed
            .GroupBy(c => c.EditionId)
            .ToDictionary(g => g.Key, g => g.OrderBy(c => c.CreatedAt).ThenBy(c => c.Id).First());
        var details = await db.Editions
            .Where(e => ids.Contains(e.Id))
            .Select(e => new { e.Id, e.CoverImageId, Author = e.Contributors.Where(c => c.Role == ContributorRole.Author).OrderBy(c => c.Position).Select(c => c.Person.Name).FirstOrDefault() })
            .ToDictionaryAsync(e => e.Id, cancellationToken);

        SummaryEdition Row(Guid editionId, string title, int year)
        {
            var copy = firstCopy[editionId];
            var edition = details[editionId];
            return new SummaryEdition(editionId, copy.Id, title, edition.Author, year, copy.UserCoverImageId ?? edition.CoverImageId);
        }

        // Only people with Role = Author count; a person on one edition twice still counts each copy once.
        var authors = await owned
            .SelectMany(x => x.Edition.Contributors
                .Where(c => c.Role == ContributorRole.Author)
                .Select(c => new { x.Copy.Id, EditionId = x.Edition.Id, c.PersonId, c.Person.Name, c.Person.SortName }))
            .GroupBy(x => new { x.PersonId, x.Name, x.SortName })
            .Select(g => new
            {
                g.Key.PersonId,
                g.Key.Name,
                g.Key.SortName,
                Copies = g.Select(x => x.Id).Distinct().Count(),
                Editions = g.Select(x => x.EditionId).Distinct().Count(),
            })
            .OrderByDescending(a => a.Copies).ThenBy(a => a.SortName)
            .Take(AuthorCount)
            .ToListAsync(cancellationToken);

        var decades = await withYear
            .GroupBy(x => x.Edition.PublicationYear!.Value / 10 * 10)
            .Select(g => new { Decade = g.Key, Copies = g.Count() })
            .ToListAsync(cancellationToken);

        var formats = await owned
            .Where(x => x.Edition.Format != null)
            .GroupBy(x => x.Edition.Format!.Value)
            .Select(g => new { Format = g.Key, Copies = g.Count() })
            .ToListAsync(cancellationToken);

        var signedCount = await db.Copies.CountAsync(c => c.IsSigned, cancellationToken);
        var recentSigned = await owned
            .Where(x => x.Copy.IsSigned)
            .OrderByDescending(x => x.Copy.CreatedAt).ThenBy(x => x.Copy.Id)
            .Take(SignedListSize)
            .Select(x => new
            {
                x.Copy.Id,
                x.Edition.Title,
                Author = x.Edition.Contributors.Where(c => c.Role == ContributorRole.Author).OrderBy(c => c.Position).Select(c => c.Person.Name).FirstOrDefault(),
                Cover = x.Copy.UserCoverImageId ?? x.Edition.CoverImageId,
                x.Copy.SignedNotes,
            })
            .ToListAsync(cancellationToken);

        return new SummaryData(
            totalCopies,
            editionsTotal,
            editionsWithYear,
            [.. oldest.Select(e => Row(e.EditionId, e.Title, e.Year))],
            [.. newest.Select(e => Row(e.EditionId, e.Title, e.Year))],
            [.. authors.Select(a => new SummaryAuthor(a.PersonId, a.Name, a.Copies, a.Editions))],
            decades.ToDictionary(d => d.Decade, d => d.Copies),
            [.. formats.OrderByDescending(f => f.Copies).ThenBy(f => f.Format).Select(f => new SummaryFormat(f.Format, f.Copies))],
            signedCount,
            [.. recentSigned.Select(s => new SummarySignedCopy(s.Id, s.Title, s.Author, s.Cover, FirstLine(s.SignedNotes)))]);
    }

    // The first Role = Author contributor, by position, is written inline in each query: EF Core translates
    // expressions, not calls to helper methods.

    private static string? FirstLine(string? notes)
    {
        var line = notes?.Split('\n', 2)[0].Trim();
        return string.IsNullOrEmpty(line) ? null : line;
    }
}
