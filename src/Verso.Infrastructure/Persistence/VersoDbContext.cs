using Microsoft.EntityFrameworkCore;
using Verso.Application.Libraries;
using Verso.Domain.Catalog;
using Verso.Domain.Libraries;

namespace Verso.Infrastructure.Persistence;

/// <summary>
/// The EF Core unit of work for Verso. Names are snake_case in the database (EFCore.NamingConventions).
/// Copies, tags and their links are filtered to <see cref="ICurrentLibrary"/>; editions and people are a
/// shared catalog and are not.
/// </summary>
public sealed class VersoDbContext(DbContextOptions<VersoDbContext> options, ICurrentLibrary currentLibrary)
    : DbContext(options)
{
    /// <summary>The name of the query filter that scopes data to the current library.</summary>
    public const string LibraryFilter = "Library";

    public DbSet<Library> Libraries => Set<Library>();

    public DbSet<Edition> Editions => Set<Edition>();

    public DbSet<Person> People => Set<Person>();

    public DbSet<Copy> Copies => Set<Copy>();

    public DbSet<Tag> Tags => Set<Tag>();

    public DbSet<CopyTag> CopyTags => Set<CopyTag>();

    /// <summary>
    /// Read by the query filters each time a query runs. EF Core turns this member access into a query
    /// parameter, so one compiled model serves every library. Null (no library) matches no rows.
    /// </summary>
    internal Guid? CurrentLibraryId => currentLibrary.LibraryId;

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Enums are stored as their names (docs/SPEC.md 6), so the data stays readable and reordering
        // enum members cannot corrupt it.
        configurationBuilder.Properties<BookFormat>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<ContributorRole>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<EditionSource>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<CopyCondition>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<ReadingStatus>().HaveConversion<string>().HaveMaxLength(32);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Trigram indexes for fuzzy and partial-word search (docs/SPEC.md 6 and 9).
        modelBuilder.HasPostgresExtension("pg_trgm");

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(VersoDbContext).Assembly);

        modelBuilder.Entity<Copy>().HasQueryFilter(LibraryFilter, c => c.LibraryId == CurrentLibraryId);
        modelBuilder.Entity<Tag>().HasQueryFilter(LibraryFilter, t => t.LibraryId == CurrentLibraryId);
        modelBuilder.Entity<CopyTag>().HasQueryFilter(LibraryFilter, ct => ct.LibraryId == CurrentLibraryId);
    }
}
