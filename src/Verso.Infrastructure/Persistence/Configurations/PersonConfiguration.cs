using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Verso.Domain.Catalog;

namespace Verso.Infrastructure.Persistence.Configurations;

internal sealed class PersonConfiguration : IEntityTypeConfiguration<Person>
{
    public void Configure(EntityTypeBuilder<Person> builder)
    {
        builder.ToTable("people");
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Name).HasMaxLength(Person.NameMaxLength);
        builder.Property(p => p.SortName).HasMaxLength(Person.NameMaxLength);
        builder.Property(p => p.NormalizedName).HasMaxLength(Person.NameMaxLength);
        builder.Property(p => p.ProviderKey).HasMaxLength(Person.ProviderKeyMaxLength);

        // Lookups for de-duplication (docs/SPEC.md 5.2).
        builder.HasIndex(p => p.NormalizedName);
        builder.HasIndex(p => p.ProviderKey);
    }
}
