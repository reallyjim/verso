using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Verso.Domain.Libraries;
using Verso.Infrastructure.Identity;

namespace Verso.Infrastructure.Persistence.Configurations;

internal sealed class LibraryConfiguration : IEntityTypeConfiguration<Library>
{
    public void Configure(EntityTypeBuilder<Library> builder)
    {
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.Name).HasMaxLength(Library.NameMaxLength);

        builder.HasOne<VersoUser>().WithMany().HasForeignKey(l => l.OwnerUserId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class LibraryMembershipConfiguration : IEntityTypeConfiguration<LibraryMembership>
{
    public void Configure(EntityTypeBuilder<LibraryMembership> builder)
    {
        // A user has exactly one membership in v1, so the user is the key.
        builder.HasKey(m => m.UserId);
        builder.HasIndex(m => m.LibraryId);
        builder.HasOne<VersoUser>().WithOne().HasForeignKey<LibraryMembership>(m => m.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Library>().WithMany().HasForeignKey(m => m.LibraryId).OnDelete(DeleteBehavior.Restrict);
    }
}
