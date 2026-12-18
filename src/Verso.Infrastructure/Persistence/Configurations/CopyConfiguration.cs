using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Verso.Domain.Catalog;
using Verso.Domain.Libraries;
using Verso.Infrastructure.Identity;

namespace Verso.Infrastructure.Persistence.Configurations;

internal sealed class CopyConfiguration : IEntityTypeConfiguration<Copy>
{
    public void Configure(EntityTypeBuilder<Copy> builder)
    {
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Location).HasMaxLength(Copy.LocationMaxLength);
        builder.Property(c => c.SignedNotes).HasMaxLength(Copy.SignedNotesMaxLength);
        builder.Property(c => c.AcquisitionSource).HasMaxLength(Copy.AcquisitionSourceMaxLength);
        builder.Property(c => c.PersonalNotes).HasMaxLength(Copy.PersonalNotesMaxLength);
        builder.Property(c => c.Version).IsRowVersion();

        // Money as numeric(12,2) plus a three-letter currency code (docs/SPEC.md 6). Both columns are null
        // when there is no price.
        builder.ComplexProperty(c => c.PurchasePrice, price =>
        {
            price.Property(m => m.Amount).HasColumnName("purchase_price_amount").HasPrecision(12, 2);
            price.Property(m => m.Currency).HasColumnName("purchase_price_currency").HasMaxLength(3).IsFixedLength();
        });

        builder.HasOne<Library>().WithMany().HasForeignKey(c => c.LibraryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Edition>().WithMany().HasForeignKey(c => c.EditionId).OnDelete(DeleteBehavior.Restrict);

        // (library_id, id) is a second key so copy_tags can reference a copy together with its library.
        builder.HasAlternateKey(c => new { c.LibraryId, c.Id });

        builder.HasMany(c => c.Tags)
            .WithOne()
            .HasForeignKey(ct => new { ct.LibraryId, ct.CopyId })
            .HasPrincipalKey(c => new { c.LibraryId, c.Id })
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(c => c.Tags).UsePropertyAccessMode(PropertyAccessMode.Field);

        // Required indexes (docs/SPEC.md 6).
        builder.HasIndex(c => new { c.LibraryId, c.EditionId });
        builder.HasIndex(c => new { c.LibraryId, c.ReadingStatus });
        builder.HasIndex(c => c.LibraryId).HasFilter("deleted_at IS NULL");

        // Who trashed the copy. Users are never deleted in v1; if one ever is, the copy simply forgets who.
        builder.HasOne<VersoUser>().WithMany().HasForeignKey(c => c.DeletedByUserId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class TagConfiguration : IEntityTypeConfiguration<Tag>
{
    public void Configure(EntityTypeBuilder<Tag> builder)
    {
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Name).HasMaxLength(Tag.NameMaxLength);
        builder.Property(t => t.NormalizedName).HasMaxLength(Tag.NameMaxLength);

        builder.HasOne<Library>().WithMany().HasForeignKey(t => t.LibraryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasAlternateKey(t => new { t.LibraryId, t.Id });

        // Tag names are unique per library, ignoring case (docs/SPEC.md 5.2).
        builder.HasIndex(t => new { t.LibraryId, t.NormalizedName }).IsUnique();
    }
}

internal sealed class CopyTagConfiguration : IEntityTypeConfiguration<CopyTag>
{
    public void Configure(EntityTypeBuilder<CopyTag> builder)
    {
        builder.ToTable("copy_tags");
        builder.HasKey(ct => new { ct.CopyId, ct.TagId });

        // Both foreign keys include library_id, so the database itself refuses to link a copy to a tag
        // from another library.
        builder.HasOne<Tag>()
            .WithMany()
            .HasForeignKey(ct => new { ct.LibraryId, ct.TagId })
            .HasPrincipalKey(t => new { t.LibraryId, t.Id })
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(ct => new { ct.LibraryId, ct.TagId });
    }
}

internal sealed class DuplicateDismissalConfiguration : IEntityTypeConfiguration<DuplicateDismissal>
{
    public void Configure(EntityTypeBuilder<DuplicateDismissal> builder)
    {
        builder.ToTable("duplicate_dismissals", t => t.HasCheckConstraint("ck_duplicate_dismissals_order", "copy_a_id < copy_b_id"));
        builder.HasKey(d => new { d.LibraryId, d.CopyAId, d.CopyBId });

        // Both foreign keys include library_id (like copy_tags), so a pair can only join two copies of one
        // library, and the database removes the pair when either copy is deleted forever or purged. Soft
        // deleting a copy (the Trash) leaves the row, so restoring the copy keeps the decision.
        builder.HasOne<Copy>().WithMany()
            .HasForeignKey(d => new { d.LibraryId, d.CopyAId })
            .HasPrincipalKey(c => new { c.LibraryId, c.Id })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Copy>().WithMany()
            .HasForeignKey(d => new { d.LibraryId, d.CopyBId })
            .HasPrincipalKey(c => new { c.LibraryId, c.Id })
            .OnDelete(DeleteBehavior.Cascade);

        // Who decided. Users are never deleted in v1; if one ever is, the row keeps the decision.
        builder.HasOne<VersoUser>().WithMany().HasForeignKey(d => d.DismissedByUserId).OnDelete(DeleteBehavior.Restrict);

        // Finding every decision about one copy (the key's leading columns cover copy A).
        builder.HasIndex(d => new { d.LibraryId, d.CopyBId });
    }
}
