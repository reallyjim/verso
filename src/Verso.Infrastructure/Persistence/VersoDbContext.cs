using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Verso.Application.Libraries;
using Verso.Domain.Accounts;
using Verso.Domain.Activity;
using Verso.Domain.Catalog;
using Verso.Domain.Libraries;
using Verso.Infrastructure.Identity;

namespace Verso.Infrastructure.Persistence;

/// <summary>
/// The EF Core unit of work for Verso. Names are snake_case in the database (EFCore.NamingConventions).
/// Copies, tags and their links are filtered to <see cref="ICurrentLibrary"/>; editions and people are a
/// shared catalog and are not. It also holds the ASP.NET Core Identity tables (users, roles and so on).
/// </summary>
public sealed class VersoDbContext(DbContextOptions<VersoDbContext> options, ICurrentLibrary currentLibrary)
    : IdentityDbContext<VersoUser, IdentityRole<Guid>, Guid>(options)
{
    /// <summary>The name of the query filter that scopes data to the current library.</summary>
    public const string LibraryFilter = "Library";

    /// <summary>
    /// The name of the query filter that hides copies in the Trash (docs/SPEC.md 12.8). Only the Trash
    /// queries switch it off, with <c>IgnoreQueryFilters([NotTrashedFilter])</c>, which keeps the library filter on.
    /// </summary>
    public const string NotTrashedFilter = "NotTrashed";

    public DbSet<Library> Libraries => Set<Library>();

    public DbSet<LibraryMembership> LibraryMemberships => Set<LibraryMembership>();

    public DbSet<Edition> Editions => Set<Edition>();

    public DbSet<Person> People => Set<Person>();

    public DbSet<Copy> Copies => Set<Copy>();

    public DbSet<Tag> Tags => Set<Tag>();

    public DbSet<CopyTag> CopyTags => Set<CopyTag>();

    public DbSet<DuplicateDismissal> DuplicateDismissals => Set<DuplicateDismissal>();

    public DbSet<Invitation> Invitations => Set<Invitation>();

    public DbSet<ActivityEntry> ActivityEntries => Set<ActivityEntry>();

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
        configurationBuilder.Properties<CoverStatus>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<CoverSource>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<CopyCondition>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<ReadingStatus>().HaveConversion<string>().HaveMaxLength(32);
    }

    // Identity's default table names ("AspNetUsers", ...) shortened; the snake_case convention lower-cases them.
    // Identity also names its indexes itself; rename them to match the snake_case convention.
    private static void NameIdentityTables(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<VersoUser>(user =>
        {
            user.ToTable("users");
            user.HasIndex(u => u.NormalizedUserName).HasDatabaseName("ix_users_normalized_user_name");
            user.HasIndex(u => u.NormalizedEmail).HasDatabaseName("ix_users_normalized_email");
        });
        modelBuilder.Entity<IdentityRole<Guid>>(role =>
        {
            role.ToTable("roles");
            role.HasIndex(r => r.NormalizedName).HasDatabaseName("ix_roles_normalized_name");
        });
        modelBuilder.Entity<IdentityUserRole<Guid>>().ToTable("user_roles");
        modelBuilder.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        modelBuilder.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        modelBuilder.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");
        modelBuilder.Entity<IdentityRoleClaim<Guid>>().ToTable("role_claims");
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Trigram indexes for fuzzy and partial-word search (docs/SPEC.md 6 and 9).
        modelBuilder.HasPostgresExtension("pg_trgm");

        // Identity's own tables. Must run before our configurations so ours can refer to users.
        base.OnModelCreating(modelBuilder);
        NameIdentityTables(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(VersoDbContext).Assembly);

        modelBuilder.HasDbFunction(typeof(AttentionFunctions).GetMethod(nameof(AttentionFunctions.MatchKey))!)
            .HasName("verso_match_key");

        modelBuilder.Entity<Copy>()
            .HasQueryFilter(LibraryFilter, c => c.LibraryId == CurrentLibraryId)
            .HasQueryFilter(NotTrashedFilter, c => c.DeletedAt == null);
        // Entries are read per library; only the retention job switches this off.
        modelBuilder.Entity<ActivityEntry>().HasQueryFilter(LibraryFilter, a => a.LibraryId == CurrentLibraryId);
        modelBuilder.Entity<Tag>().HasQueryFilter(LibraryFilter, t => t.LibraryId == CurrentLibraryId);
        modelBuilder.Entity<CopyTag>().HasQueryFilter(LibraryFilter, ct => ct.LibraryId == CurrentLibraryId);
        modelBuilder.Entity<DuplicateDismissal>().HasQueryFilter(LibraryFilter, d => d.LibraryId == CurrentLibraryId);
    }
}
