using Verso.Domain.Catalog;
using Verso.Domain.Common;
using Verso.Domain.Libraries;
using Verso.Infrastructure.Identity;

namespace Verso.Integration.Tests.Persistence;

/// <summary>Builders for test data. Every call creates new IDs, so tests sharing one database don't collide.</summary>
internal static class Seed
{
    public static readonly DateTimeOffset Now = new(2026, 6, 15, 12, 0, 0, TimeSpan.Zero);

    private static long _isbnCounter = Random.Shared.NextInt64(0, 100_000_000);

    /// <summary>A valid ISBN-13 that no other test uses.</summary>
    public static Isbn UniqueIsbn()
    {
        var body = "978" + (Interlocked.Increment(ref _isbnCounter) % 1_000_000_000).ToString("D9");
        var sum = body.Select((c, i) => (c - '0') * (i % 2 == 0 ? 1 : 3)).Sum();
        return Isbn.Parse(body + (10 - sum % 10) % 10);
    }

    /// <summary>A library and the user who owns it (libraries.owner_user_id must point at a real user). Save both.</summary>
    public static (Library Library, VersoUser Owner) Library(string name = "Home")
    {
        var id = Guid.CreateVersion7();
        var owner = new VersoUser { Id = id, UserName = $"{id}@verso.test", Email = $"{id}@verso.test", CreatedAt = Now };
        return (Verso.Domain.Libraries.Library.Create(name, owner.Id, Now), owner);
    }

    public static Edition Edition(string title = "The Hobbit", string author = "J. R. R. Tolkien", Isbn? isbn = null) =>
        Verso.Domain.Catalog.Edition.Create(
            new EditionDetails(title, Publisher: "HarperCollins", PublicationYear: 1937, Format: BookFormat.Hardcover),
            [new Contribution(Person.Create(author, Now))],
            Now,
            isbn ?? UniqueIsbn());
}
