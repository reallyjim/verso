using Verso.Domain.Catalog;
using Verso.Domain.Common;
using Verso.Domain.Libraries;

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

    public static Library Library(string name = "Home") => Verso.Domain.Libraries.Library.Create(name, Guid.CreateVersion7(), Now);

    public static Edition Edition(string title = "The Hobbit", string author = "J. R. R. Tolkien", Isbn? isbn = null) =>
        Verso.Domain.Catalog.Edition.Create(
            new EditionDetails(title, Publisher: "HarperCollins", PublicationYear: 1937, Format: BookFormat.Hardcover),
            [new Contribution(Person.Create(author, Now))],
            Now,
            isbn ?? UniqueIsbn());
}
