using Microsoft.EntityFrameworkCore;
using Npgsql;
using Verso.Domain.Common;
using Verso.Domain.Libraries;
using Verso.Infrastructure.Persistence;

namespace Verso.Integration.Tests.Persistence;

/// <summary>
/// docs/SPEC.md 17 and acceptance criterion 12: with two libraries in the database, data from one is never
/// visible through a context scoped to the other. The database also refuses cross-library links.
/// </summary>
[Collection(PostgresCollection.Name)]
public class LibraryIsolationTests(PostgresDatabase database)
{
    private sealed record SeededLibrary(Library Library, Copy Copy, Tag Tag);

    private async Task<(SeededLibrary A, SeededLibrary B)> SeedTwoLibrariesSharingAnEdition()
    {
        var edition = Seed.Edition();
        var (a, alice) = Seed.Library("Alice's books");
        var (b, bob) = Seed.Library("Bob's books");
        var copyA = Copy.Create(a.Id, edition.Id, new CopyDetails { Location = "Study" }, Seed.Now);
        var copyB = Copy.Create(b.Id, edition.Id, new CopyDetails { Location = "Attic" }, Seed.Now);
        var tagA = Tag.Create(a.Id, "Fantasy", Seed.Now);
        var tagB = Tag.Create(b.Id, "Fantasy", Seed.Now); // same name, different library: allowed
        copyA.SetTags([tagA], Seed.Now);
        copyB.SetTags([tagB], Seed.Now);

        await using var db = database.CreateContext(libraryId: null);
        db.AddRange(alice, bob, edition, a, b, tagA, tagB, copyA, copyB);
        await db.SaveChangesAsync();
        return (new SeededLibrary(a, copyA, tagA), new SeededLibrary(b, copyB, tagB));
    }

    [Fact]
    public async Task A_library_sees_only_its_own_copies_tags_and_links()
    {
        var (a, b) = await SeedTwoLibrariesSharingAnEdition();

        await using var db = database.CreateContext(a.Library.Id);

        var copies = await db.Copies.Where(c => c.Id == a.Copy.Id || c.Id == b.Copy.Id).Select(c => c.Id).ToListAsync();
        var tags = await db.Tags.Where(t => t.Id == a.Tag.Id || t.Id == b.Tag.Id).Select(t => t.Id).ToListAsync();
        var links = await db.CopyTags.Where(ct => ct.CopyId == a.Copy.Id || ct.CopyId == b.Copy.Id).Select(ct => ct.TagId).ToListAsync();

        Assert.Equal([a.Copy.Id], copies);
        Assert.Equal([a.Tag.Id], tags);
        Assert.Equal([a.Tag.Id], links);
    }

    [Fact]
    public async Task Another_librarys_copy_cannot_be_loaded_by_id()
    {
        var (a, b) = await SeedTwoLibrariesSharingAnEdition();

        await using var db = database.CreateContext(a.Library.Id);

        Assert.Null(await db.Copies.FindAsync(b.Copy.Id));
        Assert.Null(await db.Copies.SingleOrDefaultAsync(c => c.Id == b.Copy.Id));
        Assert.False(await db.Tags.AnyAsync(t => t.Id == b.Tag.Id));
    }

    [Fact]
    public async Task Without_a_current_library_no_library_data_is_visible()
    {
        var (a, b) = await SeedTwoLibrariesSharingAnEdition();

        await using var db = database.CreateContext(libraryId: null);

        Assert.False(await db.Copies.AnyAsync(c => c.Id == a.Copy.Id || c.Id == b.Copy.Id));
        Assert.False(await db.Tags.AnyAsync(t => t.Id == a.Tag.Id || t.Id == b.Tag.Id));

        // The data is there: only the filter hides it.
        Assert.Equal(2, await db.Copies.IgnoreQueryFilters([VersoDbContext.LibraryFilter])
            .CountAsync(c => c.Id == a.Copy.Id || c.Id == b.Copy.Id));
    }

    [Fact]
    public async Task The_shared_catalog_is_visible_to_every_library()
    {
        var (a, b) = await SeedTwoLibrariesSharingAnEdition();

        await using var dbA = database.CreateContext(a.Library.Id);
        await using var dbB = database.CreateContext(b.Library.Id);

        Assert.True(await dbA.Editions.AnyAsync(e => e.Id == a.Copy.EditionId));
        Assert.True(await dbB.Editions.AnyAsync(e => e.Id == a.Copy.EditionId));
    }

    [Fact]
    public async Task The_database_refuses_to_tag_a_copy_with_another_librarys_tag()
    {
        var (a, b) = await SeedTwoLibrariesSharingAnEdition();

        // Bypass the domain (which already refuses this) to prove the database enforces it too.
        var ex = await Assert.ThrowsAsync<PostgresException>(() => database.ExecuteAsync(
            "INSERT INTO copy_tags (copy_id, tag_id, library_id) VALUES ($1, $2, $3)", a.Copy.Id, b.Tag.Id, a.Library.Id));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, ex.SqlState);

        ex = await Assert.ThrowsAsync<PostgresException>(() => database.ExecuteAsync(
            "INSERT INTO copy_tags (copy_id, tag_id, library_id) VALUES ($1, $2, $3)", a.Copy.Id, b.Tag.Id, b.Library.Id));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, ex.SqlState);
    }

    [Fact]
    public async Task Tag_names_are_unique_per_library_ignoring_case()
    {
        var (a, _) = await SeedTwoLibrariesSharingAnEdition();

        await using var db = database.CreateContext(a.Library.Id);
        db.Tags.Add(Tag.Create(a.Library.Id, "  FANTASY ", Seed.Now));

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(ex.InnerException).SqlState);
    }

    [Fact]
    public async Task A_copy_round_trips_with_price_tags_and_flags()
    {
        var (a, _) = await SeedTwoLibrariesSharingAnEdition();
        var signed = Tag.Create(a.Library.Id, "Signed editions", Seed.Now);

        await using (var db = database.CreateContext(a.Library.Id))
        {
            var copy = await db.Copies.Include(c => c.Tags).SingleAsync(c => c.Id == a.Copy.Id);
            db.Tags.Add(signed);
            copy.Update(new CopyDetails
            {
                IsSigned = true,
                SignedNotes = "Signed at the 2019 Decatur Book Festival",
                PurchasePrice = new Money(24.99m, "USD"),
                DateAcquired = new DateOnly(2019, 8, 31),
                ReadingStatus = ReadingStatus.Read,
                PersonalRating = 5,
            }, Seed.Now);
            copy.SetTags([a.Tag, signed], Seed.Now);
            await db.SaveChangesAsync();
        }

        await using (var db = database.CreateContext(a.Library.Id))
        {
            var copy = await db.Copies.Include(c => c.Tags).SingleAsync(c => c.Id == a.Copy.Id);
            Assert.True(copy.IsSigned);
            Assert.Equal("Signed at the 2019 Decatur Book Festival", copy.SignedNotes);
            Assert.Equal(new Money(24.99m, "USD"), copy.PurchasePrice);
            Assert.Equal(new DateOnly(2019, 8, 31), copy.DateAcquired);
            Assert.Equal(ReadingStatus.Read, copy.ReadingStatus);
            Assert.Equal(5, copy.PersonalRating);
            Assert.Equal(new[] { a.Tag.Id, signed.Id }.Order(), copy.Tags.Select(t => t.TagId).Order());
        }
    }

    [Fact]
    public async Task A_copy_without_a_price_stores_no_price()
    {
        var (a, _) = await SeedTwoLibrariesSharingAnEdition();

        await using var db = database.CreateContext(a.Library.Id);
        var copy = await db.Copies.SingleAsync(c => c.Id == a.Copy.Id);

        Assert.Null(copy.PurchasePrice);
    }

    [Fact]
    public async Task A_stale_copy_update_is_rejected()
    {
        var (a, _) = await SeedTwoLibrariesSharingAnEdition();

        await using var first = database.CreateContext(a.Library.Id);
        await using var second = database.CreateContext(a.Library.Id);
        var one = await first.Copies.SingleAsync(c => c.Id == a.Copy.Id);
        var two = await second.Copies.SingleAsync(c => c.Id == a.Copy.Id);

        one.Update(new CopyDetails { Location = "Living room" }, Seed.Now);
        await first.SaveChangesAsync();

        two.Update(new CopyDetails { Location = "Bedroom" }, Seed.Now);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    }
}
