using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Verso.Domain.Activity;

namespace Verso.Infrastructure.Persistence.Configurations;

internal sealed class ActivityEntryConfiguration : IEntityTypeConfiguration<ActivityEntry>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void Configure(EntityTypeBuilder<ActivityEntry> builder)
    {
        builder.ToTable("activity_log");
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.UserEmail).HasMaxLength(ActivityEntry.EmailMaxLength);
        builder.Property(a => a.Summary).HasMaxLength(ActivityEntry.SummaryMaxLength);
        builder.Property(a => a.Action).HasConversion<string>().HasMaxLength(48);
        builder.Property(a => a.EntityType).HasConversion<string>().HasMaxLength(32);

        // Changed fields and counts as JSON (docs/SPEC.md 5.2), read back into the same record.
        builder.Property(a => a.Details)
            .HasColumnType("jsonb")
            .HasConversion(
                d => d == null ? null : JsonSerializer.Serialize(d, Json),
                s => s == null ? null : JsonSerializer.Deserialize<ActivityDetails>(s, Json));

        // No foreign key to users: the entry keeps the user's address itself and must outlive the account.
        // None to libraries either: an empty library can be deleted (docs/SPEC.md 5.1), and the append-only log
        // keeps its entries until the retention job removes them.

        // The page lists a library's newest entries first; the detail page's "History" filters by entity.
        builder.HasIndex(a => new { a.LibraryId, a.OccurredAt }).IsDescending(false, true);
        builder.HasIndex(a => a.EntityId);
    }
}
