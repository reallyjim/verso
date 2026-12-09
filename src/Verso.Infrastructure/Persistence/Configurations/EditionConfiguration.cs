using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NpgsqlTypes;
using Verso.Domain.Catalog;

namespace Verso.Infrastructure.Persistence.Configurations;

internal sealed class EditionConfiguration : IEntityTypeConfiguration<Edition>
{
    /// <summary>Shadow property (not on the domain class) holding the full-text search document.</summary>
    public const string SearchVector = "SearchVector";

    public void Configure(EntityTypeBuilder<Edition> builder)
    {
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Isbn13).HasMaxLength(13).IsFixedLength();
        builder.Property(e => e.Isbn10).HasMaxLength(10).IsFixedLength();
        builder.Property(e => e.Title).HasMaxLength(Edition.TitleMaxLength);
        builder.Property(e => e.Subtitle).HasMaxLength(Edition.SubtitleMaxLength);
        builder.Property(e => e.EditionStatement).HasMaxLength(Edition.EditionStatementMaxLength);
        builder.Property(e => e.AuthorNames).HasMaxLength(4_000);
        builder.Property(e => e.PrimaryAuthorSortName).HasMaxLength(Person.NameMaxLength);
        builder.Property(e => e.Publisher).HasMaxLength(Edition.PublisherMaxLength);
        builder.Property(e => e.Language).HasMaxLength(Edition.LanguageMaxLength);
        builder.Property(e => e.Description).HasMaxLength(Edition.DescriptionMaxLength);
        builder.Property(e => e.SourceKey).HasMaxLength(Edition.SourceKeyMaxLength);
        builder.PrimitiveCollection(e => e.Subjects); // a Postgres text[] column

        // An explicit version, raised by the domain when the bibliographic data is edited (docs/SPEC.md 11.1).
        // Not Postgres' xmin like on copies: the cover worker updates the cover fields after the user has
        // loaded the edition, and that must not make the user's edit conflict.
        builder.Property(e => e.Version).IsConcurrencyToken();

        builder.HasMany(e => e.Contributors)
            .WithOne()
            .HasForeignKey(c => c.EditionId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(e => e.Contributors).UsePropertyAccessMode(PropertyAccessMode.Field);

        // ISBN-13 is unique across the catalog; manual editions may have none (docs/SPEC.md 5.3 and 6).
        builder.HasIndex(e => e.Isbn13).IsUnique().HasFilter("isbn13 IS NOT NULL");

        // Full-text search: a stored generated column, weighted so title matches rank above author,
        // subtitle and publisher matches. The 'simple' configuration does no stemming, which suits titles
        // and names in any language; trigram indexes below cover typos and partial words.
        builder.Property<NpgsqlTsVector>(SearchVector)
            .HasComputedColumnSql(
                "setweight(to_tsvector('simple', coalesce(title, '')), 'A') || " +
                "setweight(to_tsvector('simple', coalesce(author_names, '')), 'B') || " +
                "setweight(to_tsvector('simple', coalesce(subtitle, '')), 'C') || " +
                "setweight(to_tsvector('simple', coalesce(publisher, '')), 'D')",
                stored: true);
        builder.HasIndex(SearchVector).HasMethod("gin");

        // Fuzzy and prefix matching on title and author names (pg_trgm).
        builder.HasIndex(e => e.Title).HasMethod("gin").HasOperators("gin_trgm_ops")
            .HasDatabaseName("ix_editions_title_trgm");
        builder.HasIndex(e => e.AuthorNames).HasMethod("gin").HasOperators("gin_trgm_ops")
            .HasDatabaseName("ix_editions_author_names_trgm");
    }
}

internal sealed class EditionContributorConfiguration : IEntityTypeConfiguration<EditionContributor>
{
    public void Configure(EntityTypeBuilder<EditionContributor> builder)
    {
        builder.ToTable("edition_contributors");
        builder.HasKey(c => new { c.EditionId, c.Position });
        builder.HasOne(c => c.Person)
            .WithMany()
            .HasForeignKey(c => c.PersonId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(c => c.PersonId);
    }
}
