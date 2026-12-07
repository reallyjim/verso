using Verso.Application.Common;
using Verso.Application.Libraries;
using Verso.Domain.Catalog;
using Verso.Domain.Common;
using Verso.Domain.Libraries;

namespace Verso.Application.Books;

/// <summary>
/// Turns an <see cref="EditionInput"/> into a new or updated <see cref="Edition"/>: parses the ISBN, checks it
/// is not already in the catalog, and reuses existing people for author names (docs/SPEC.md 5.2).
/// </summary>
public sealed class EditionWriter(IEditionRepository editions, IPersonRepository people)
{
    public async Task<Edition> CreateAsync(EditionInput input, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var isbn = await ParseUnusedIsbnAsync(input.Isbn, exceptEditionId: null, cancellationToken);
        var contributors = await ResolveContributorsAsync(input.Authors, now, cancellationToken);
        var edition = Edition.Create(Details(input), contributors, now, isbn, input.HasUnknownAuthor);
        editions.Add(edition);
        return edition;
    }

    public async Task UpdateAsync(Edition edition, EditionInput input, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var isbn = await ParseUnusedIsbnAsync(input.Isbn, edition.Id, cancellationToken);
        var contributors = await ResolveContributorsAsync(input.Authors, now, cancellationToken);
        edition.Update(Details(input), contributors, now, input.HasUnknownAuthor);
        edition.SetIsbn(isbn);
    }

    private static EditionDetails Details(EditionInput input) => new(
        input.Title, input.Subtitle, input.EditionStatement, input.Publisher, input.PublicationYear,
        input.PageCount, input.Language, input.Description, input.Format);

    private async Task<Isbn?> ParseUnusedIsbnAsync(string? input, Guid? exceptEditionId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }

        var isbn = Isbn.Parse(input);
        if (await editions.IsbnInUseAsync(isbn.Isbn13, exceptEditionId, cancellationToken))
        {
            throw ValidationFailedException.For("isbn", "Another edition in the catalog already has this ISBN.");
        }

        return isbn;
    }

    private async Task<List<Contribution>> ResolveContributorsAsync(
        IReadOnlyList<ContributorInput>? authors, DateTimeOffset now, CancellationToken cancellationToken)
    {
        authors ??= [];
        var wanted = authors
            .Where(a => !string.IsNullOrWhiteSpace(a.Name))
            .Select(a => (Input: a, Normalized: Person.NormalizeName(a.Name)))
            .ToList();
        var existing = await people.FindByNormalizedNamesAsync(wanted.Select(w => w.Normalized).Distinct().ToList(), cancellationToken);

        // One person per normalized name. Prefer a manually entered person over a provider's, so manual
        // entries stay consistent with each other; slice (e) matches provider authors by their key.
        var byName = existing
            .OrderBy(p => p.ProviderKey is null ? 0 : 1)
            .GroupBy(p => p.NormalizedName)
            .ToDictionary(g => g.Key, g => g.First());

        var contributors = new List<Contribution>(wanted.Count);
        foreach (var (input, normalized) in wanted)
        {
            if (!byName.TryGetValue(normalized, out var person))
            {
                person = Person.Create(input.Name, now);
                people.Add(person);
                byName[normalized] = person;
            }

            contributors.Add(new Contribution(person, input.Role));
        }

        return contributors;
    }
}

/// <summary>Finds the current library's tags by name, creating the ones that do not exist yet.</summary>
public sealed class TagResolver(ITagRepository tags)
{
    public async Task<IReadOnlyList<Tag>> ResolveAsync(
        Guid libraryId, IReadOnlyList<string>? names, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var wanted = (names ?? [])
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Select(n => Tag.Create(libraryId, n, now)) // validates and normalizes; only kept if new
            .DistinctBy(t => t.NormalizedName)
            .ToList();
        if (wanted.Count > Copy.MaxTags)
        {
            throw new DomainRuleException("tags", $"A copy can have at most {Copy.MaxTags} tags.");
        }

        var existing = (await tags.FindByNormalizedNamesAsync(wanted.Select(t => t.NormalizedName).ToList(), cancellationToken))
            .ToDictionary(t => t.NormalizedName);
        var result = new List<Tag>(wanted.Count);
        foreach (var candidate in wanted)
        {
            if (existing.TryGetValue(candidate.NormalizedName, out var tag))
            {
                result.Add(tag);
            }
            else
            {
                tags.Add(candidate);
                result.Add(candidate);
            }
        }

        return result;
    }
}

internal static class BookMapping
{
    public static EditionDto ToDto(this Edition e) => new(
        e.Id, e.Version, e.Isbn13, e.Isbn10, e.Title, e.Subtitle, e.EditionStatement,
        e.Contributors.OrderBy(c => c.Position).Select(c => new ContributorDto(c.Person.Name, c.Role)).ToList(),
        e.HasUnknownAuthor, e.Publisher, e.PublicationYear, e.PageCount, e.Language, e.Description, e.Format, e.Source);

    public static CopyDto ToDto(this Copy c, Edition edition, IEnumerable<string> tagNames) => new(
        c.Id, c.Version, edition.ToDto(), c.Condition, c.Location, c.IsSigned, c.SignedNotes, c.IsFirstEdition,
        c.IsRareCollectible, tagNames.Order(StringComparer.OrdinalIgnoreCase).ToList(), c.DateAcquired,
        c.PurchasePrice is { } price ? new MoneyDto(price.Amount, price.Currency) : null,
        c.AcquisitionSource, c.ReadingStatus, c.PersonalRating, c.PersonalNotes, c.CreatedAt, c.UpdatedAt);

    public static CopyDetails ToDetails(this CopyInput input) => new()
    {
        Condition = input.Condition,
        Location = input.Location,
        IsSigned = input.IsSigned,
        SignedNotes = input.SignedNotes,
        IsFirstEdition = input.IsFirstEdition,
        IsRareCollectible = input.IsRareCollectible,
        DateAcquired = input.DateAcquired,
        PurchasePrice = input.PurchasePrice is { } price ? new Money(price.Amount, price.Currency) : null,
        AcquisitionSource = input.AcquisitionSource,
        ReadingStatus = input.ReadingStatus,
        PersonalRating = input.PersonalRating,
        PersonalNotes = input.PersonalNotes,
    };

    /// <summary>The signed-in user's library. Every signed-in user has one, so its absence is a bug, not bad input.</summary>
    public static Guid RequireId(this ICurrentLibrary library) =>
        library.LibraryId ?? throw new InvalidOperationException("The request has no current library.");
}
