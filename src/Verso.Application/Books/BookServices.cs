using Verso.Application.Common;
using Verso.Application.Libraries;
using Verso.Application.Lookup;
using Verso.Domain.Catalog;
using Verso.Domain.Common;
using Verso.Domain.Libraries;

namespace Verso.Application.Books;

/// <summary>
/// Turns an <see cref="EditionInput"/> (typed by a user) or a provider's <see cref="BookMetadata"/> into a new
/// or updated <see cref="Edition"/>: parses the ISBN, checks it is not already in the catalog, and reuses
/// existing people for author names and provider keys (docs/SPEC.md 5.2).
/// </summary>
public sealed class EditionWriter(IEditionRepository editions, IPersonRepository people)
{
    private const int MaxProviderAuthors = 20;

    public async Task<Edition> CreateAsync(EditionInput input, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var isbn = await ParseUnusedIsbnAsync(input.Isbn, exceptEditionId: null, cancellationToken);
        var contributors = await ResolveContributorsAsync(Wanted(input.Authors), now, cancellationToken);
        var edition = Edition.Create(Details(input), contributors, now, isbn, input.HasUnknownAuthor);
        editions.Add(edition);
        return edition;
    }

    public async Task UpdateAsync(Edition edition, EditionInput input, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var isbn = await ParseUnusedIsbnAsync(input.Isbn, edition.Id, cancellationToken);
        var contributors = await ResolveContributorsAsync(Wanted(input.Authors), now, cancellationToken);
        edition.Update(Details(input), contributors, now, input.HasUnknownAuthor);
        edition.SetIsbn(isbn);
    }

    /// <summary>
    /// Adds a looked-up edition to the catalog. Provider data is cleaned rather than rejected: over-long text
    /// is cut, and an impossible year or page count is dropped, because a partial result is still useful
    /// (docs/SPEC.md 8.4). With no author at all, the edition is marked "author unknown"; the user can fix it.
    /// </summary>
    public async Task<Edition> CreateFromProviderAsync(BookMetadata data, Isbn isbn, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var wanted = data.Authors
            .Select(a => new WantedPerson(Clip(a.Name, Person.NameMaxLength) ?? "", ContributorRole.Author, Clip(a.ProviderKey, Person.ProviderKeyMaxLength)))
            .Where(a => a.Name.Length > 0)
            .DistinctBy(a => Person.NormalizeName(a.Name))
            .Take(MaxProviderAuthors)
            .ToList();
        var contributors = await ResolveContributorsAsync(wanted, now, cancellationToken);

        var details = new EditionDetails(
            Clip(data.Title, Edition.TitleMaxLength) ?? "",
            Clip(data.Subtitle, Edition.SubtitleMaxLength),
            Clip(data.EditionStatement, Edition.EditionStatementMaxLength),
            Clip(data.Publisher, Edition.PublisherMaxLength),
            data.PublicationYear is >= Edition.MinPublicationYear and var year && year <= now.Year + 2 ? year : null,
            data.PageCount is >= 1 and <= Edition.MaxPageCount ? data.PageCount : null,
            Clip(data.Language, Edition.LanguageMaxLength),
            Clip(data.Description, Edition.DescriptionMaxLength),
            data.Format);
        var edition = Edition.Create(
            details, contributors, now, isbn, hasUnknownAuthor: contributors.Count == 0, data.Source,
            Clip(data.SourceKey, Edition.SourceKeyMaxLength), data.Subjects);
        editions.Add(edition);
        return edition;
    }

    private static string? Clip(string? value, int maxLength)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength].TrimEnd();
    }

    private static EditionDetails Details(EditionInput input) => new(
        input.Title, input.Subtitle, input.EditionStatement, input.Publisher, input.PublicationYear,
        input.PageCount, input.Language, input.Description, input.Format);

    private static List<WantedPerson> Wanted(IReadOnlyList<ContributorInput>? authors) =>
        (authors ?? []).Where(a => !string.IsNullOrWhiteSpace(a.Name)).Select(a => new WantedPerson(a.Name, a.Role, null)).ToList();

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

    private sealed record WantedPerson(string Name, ContributorRole Role, string? ProviderKey);

    /// <summary>
    /// Finds or creates one person per wanted contributor:
    /// - a provider author with a key matches the person with that key, or else a manually entered person
    ///   with the same name (a different key means a different person who shares the name);
    /// - a name without a key matches a person with that name, preferring a manually entered one, so manual
    ///   entries stay consistent with each other.
    /// </summary>
    private async Task<List<Contribution>> ResolveContributorsAsync(
        List<WantedPerson> wanted, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var keys = wanted.Where(w => w.ProviderKey is not null).Select(w => w.ProviderKey!).Distinct().ToList();
        var names = wanted.Select(w => Person.NormalizeName(w.Name)).Distinct().ToList();
        var known = (await people.FindByProviderKeysAsync(keys, cancellationToken))
            .Concat(await people.FindByNormalizedNamesAsync(names, cancellationToken))
            .DistinctBy(p => p.Id)
            .OrderBy(p => p.ProviderKey is null ? 0 : 1)
            .ToList();

        var contributors = new List<Contribution>(wanted.Count);
        foreach (var w in wanted)
        {
            var normalized = Person.NormalizeName(w.Name);
            var person = w.ProviderKey is { } key
                ? known.FirstOrDefault(p => p.ProviderKey == key)
                  ?? known.FirstOrDefault(p => p.ProviderKey is null && p.NormalizedName == normalized)
                : known.FirstOrDefault(p => p.NormalizedName == normalized);
            if (person is null)
            {
                person = Person.Create(w.Name, now, providerKey: w.ProviderKey);
                people.Add(person);
                known.Add(person); // the same new name twice in one edition is one person
            }

            contributors.Add(new Contribution(person, w.Role));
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
        e.HasUnknownAuthor, e.Publisher, e.PublicationYear, e.PageCount, e.Language, e.Description, e.Format, e.Source,
        e.CoverImageId, e.CoverStatus, e.CoverSource);

    public static CopyDto ToDto(this Copy c, Edition edition, IEnumerable<string> tagNames) => new(
        c.Id, c.Version, edition.ToDto(), c.Condition, c.Location, c.IsSigned, c.SignedNotes, c.IsFirstEdition,
        c.IsRareCollectible, tagNames.Order(StringComparer.OrdinalIgnoreCase).ToList(), c.DateAcquired,
        c.PurchasePrice is { } price ? new MoneyDto(price.Amount, price.Currency) : null,
        c.AcquisitionSource, c.ReadingStatus, c.PersonalRating, c.PersonalNotes, c.UserCoverImageId, c.SignatureImageId, c.CreatedAt, c.UpdatedAt);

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
