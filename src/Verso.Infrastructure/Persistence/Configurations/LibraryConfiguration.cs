using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Verso.Domain.Libraries;

namespace Verso.Infrastructure.Persistence.Configurations;

internal sealed class LibraryConfiguration : IEntityTypeConfiguration<Library>
{
    public void Configure(EntityTypeBuilder<Library> builder)
    {
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.Name).HasMaxLength(Library.NameMaxLength);

        // The foreign key to the users table arrives with ASP.NET Core Identity in slice (c).
        // Not unique: v1 gives each user one library, but more are allowed later.
        builder.HasIndex(l => l.OwnerUserId);
    }
}
