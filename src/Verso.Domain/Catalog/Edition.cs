using Verso.Domain.Common;

namespace Verso.Domain.Catalog;

/// <summary>
/// A published edition of a book: the bibliographic data. Part of the shared catalog, so it belongs to no
/// library; an edition looked up once is reused (docs/SPEC.md 5.1). The physical books a user owns are
/// <see cref="Libraries.Copy"/> records that point here.
/// </summary>
public sealed class Edition
{
    public const int TitleMaxLength = 500;
    public const int SubtitleMaxLength = 500;
    public const int EditionStatementMaxLength = 200;
    public const int PublisherMaxLength = 200;
    public const int LanguageMaxLength = 35;
    public const int DescriptionMaxLength = 10_000;
    public const int SourceKeyMaxLength = 100;
    public const int MinPublicationYear = 1000;
    public const int MaxPageCount = 100_000;

    private readonly List<EditionContributor> _contributors = [];

    private Edition()
    {
        // For EF Core.
        Title = null!;
        AuthorNames = null!;
    }

    public Guid Id { get; private set; }

    /// <summary>Unique across the catalog when present. Null for manual editions without an ISBN.</summary>
    public string? Isbn13 { get; private set; }

    public string? Isbn10 { get; private set; }

    public string Title { get; private set; }

    public string? Subtitle { get; private set; }

    /// <summary>For example "2nd printing" or "Anniversary edition".</summary>
    public string? EditionStatement { get; private set; }

    public IReadOnlyList<EditionContributor> Contributors => _contributors;

    /// <summary>True when nobody is credited (anonymous works); otherwise at least one contributor is required.</summary>
    public bool HasUnknownAuthor { get; private set; }

    /// <summary>
    /// Contributor names in order, joined with ", ". Kept on the edition so full-text and fuzzy search can
    /// use one table (a generated column cannot read other tables). Maintained by this class only.
    /// </summary>
    public string AuthorNames { get; private set; }

    /// <summary>The first contributor's sort name, used to sort by author. Null when the author is unknown.</summary>
    public string? PrimaryAuthorSortName { get; private set; }

    public string? Publisher { get; private set; }

    public int? PublicationYear { get; private set; }

    public int? PageCount { get; private set; }

    /// <summary>A language code such as "en" or "eng", as the provider or user gave it.</summary>
    public string? Language { get; private set; }

    public string? Description { get; private set; }

    public BookFormat? Format { get; private set; }

    public Guid? CoverImageId { get; private set; }

    /// <summary>
    /// Where the cover lookup stands. Independent of <see cref="CoverImageId"/>: a refresh of an existing
    /// cover is <see cref="Catalog.CoverStatus.Pending"/> while the old cover stays in place.
    /// </summary>
    public CoverStatus CoverStatus { get; private set; }

    /// <summary>The step of the cover chain that supplied <see cref="CoverImageId"/>; null for covers from before the chain.</summary>
    public CoverSource? CoverSource { get; private set; }

    /// <summary>When the cover chain last ran to the end (found a cover or found none).</summary>
    public DateTimeOffset? CoverCheckedAt { get; private set; }

    public EditionSource Source { get; private set; }

    /// <summary>The provider's identifier for this edition, e.g. an Open Library edition key.</summary>
    public string? SourceKey { get; private set; }

    /// <summary>When the data was last fetched from <see cref="Source"/>. Null for manual editions.</summary>
    public DateTimeOffset? FetchedAt { get; private set; }

    /// <summary>Raw subjects from the provider, kept for reference and tag suggestions.</summary>
    public IReadOnlyList<string> Subjects { get; private set; } = [];

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>
    /// Concurrency token. A stale update fails instead of overwriting newer data. It counts edits of the
    /// bibliographic data only: the cover worker finishes a lookup seconds after an edition is created, and
    /// that must not make the user's own, already loaded, edit form stale.
    /// </summary>
    public uint Version { get; private set; }

    public static Edition Create(
        EditionDetails details,
        IReadOnlyList<Contribution> contributors,
        DateTimeOffset now,
        Isbn? isbn = null,
        bool hasUnknownAuthor = false,
        EditionSource source = EditionSource.Manual,
        string? sourceKey = null,
        IEnumerable<string>? subjects = null)
    {
        var edition = new Edition
        {
            Id = Guid.CreateVersion7(now),
            Source = source,
            SourceKey = Guard.Optional(sourceKey, "sourceKey", SourceKeyMaxLength),
            FetchedAt = source == EditionSource.Manual ? null : now,
            Subjects = CleanSubjects(subjects),
            CreatedAt = now,
        };
        edition.SetIsbn(isbn);
        edition.Apply(details, contributors, hasUnknownAuthor, now);

        // A book we can look a cover up for starts Pending; one with no ISBN and no provider record skips the chain.
        if (edition.CanLookUpCover)
        {
            edition.CoverStatus = CoverStatus.Pending;
        }
        else
        {
            edition.CoverStatus = CoverStatus.NotFound;
            edition.CoverCheckedAt = now;
        }

        return edition;
    }

    public void Update(
        EditionDetails details,
        IReadOnlyList<Contribution> contributors,
        DateTimeOffset now,
        bool hasUnknownAuthor = false) => Apply(details, contributors, hasUnknownAuthor, now);

    public void SetIsbn(Isbn? isbn)
    {
        Isbn13 = isbn?.Isbn13;
        Isbn10 = isbn?.Isbn10;
    }

    /// <summary>Whether the cover chain has anything to go on: an ISBN, or the provider's own record.</summary>
    public bool CanLookUpCover => Isbn13 is not null || (Source != EditionSource.Manual && SourceKey is not null);

    /// <summary>Queues the edition for a run of the cover chain (a refresh, or "find missing covers").</summary>
    public void RequestCoverLookup() => CoverStatus = CoverStatus.Pending;

    /// <summary>The chain found a cover. The caller deletes the stored file it replaces, if any.</summary>
    public void SetCover(Guid coverImageId, CoverSource source, DateTimeOffset now)
    {
        CoverImageId = coverImageId;
        CoverSource = source;
        CoverStatus = CoverStatus.Found;
        CoverCheckedAt = now;
    }

    /// <summary>The chain ran to the end without finding a cover that beats the current one (or any cover at all).</summary>
    public void FinishCoverLookup(DateTimeOffset now)
    {
        CoverStatus = CoverImageId is null ? CoverStatus.NotFound : CoverStatus.Found;
        CoverCheckedAt = now;
    }

    private void Apply(EditionDetails details, IReadOnlyList<Contribution> contributors, bool hasUnknownAuthor, DateTimeOffset now)
    {
        if (details.PublicationYear is { } year && (year < MinPublicationYear || year > now.Year + 2))
        {
            throw new DomainRuleException("publicationYear", $"The year must be between {MinPublicationYear} and {now.Year + 2}.");
        }

        if (details.PageCount is { } pages && (pages < 1 || pages > MaxPageCount))
        {
            throw new DomainRuleException("pageCount", $"The page count must be between 1 and {MaxPageCount}.");
        }

        if (contributors.Count == 0 && !hasUnknownAuthor)
        {
            throw new DomainRuleException("authors", "Add at least one author, or mark the author as unknown.");
        }

        if (contributors.Count > 0 && hasUnknownAuthor)
        {
            throw new DomainRuleException("authors", "An edition with listed authors cannot also have an unknown author.");
        }

        if (contributors.Select(c => (c.Person.Id, c.Role)).Distinct().Count() != contributors.Count)
        {
            throw new DomainRuleException("authors", "The same person is listed twice in the same role.");
        }

        Title = Guard.Required(details.Title, "title", TitleMaxLength);
        Subtitle = Guard.Optional(details.Subtitle, "subtitle", SubtitleMaxLength);
        EditionStatement = Guard.Optional(details.EditionStatement, "editionStatement", EditionStatementMaxLength);
        Publisher = Guard.Optional(details.Publisher, "publisher", PublisherMaxLength);
        PublicationYear = details.PublicationYear;
        PageCount = details.PageCount;
        Language = Guard.Optional(details.Language, "language", LanguageMaxLength);
        Description = Guard.Optional(details.Description, "description", DescriptionMaxLength);
        Format = details.Format;
        HasUnknownAuthor = hasUnknownAuthor;
        SetContributors(contributors);
        UpdatedAt = now;
        Version++;
    }

    private void SetContributors(IReadOnlyList<Contribution> contributors)
    {
        _contributors.Clear();
        for (var i = 0; i < contributors.Count; i++)
        {
            _contributors.Add(new EditionContributor(Id, contributors[i].Person, contributors[i].Role, i));
        }

        AuthorNames = string.Join(", ", contributors.Select(c => c.Person.Name));
        PrimaryAuthorSortName = contributors.Count > 0 ? contributors[0].Person.SortName : null;
    }

    private static List<string> CleanSubjects(IEnumerable<string>? subjects) =>
        subjects is null
            ? []
            : subjects
                .Select(s => s.Trim())
                .Where(s => s.Length is > 0 and <= 200)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(100)
                .ToList();
}
