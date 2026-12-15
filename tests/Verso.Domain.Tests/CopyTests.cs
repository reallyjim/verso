using Verso.Domain.Common;
using Verso.Domain.Libraries;

namespace Verso.Domain.Tests;

public class CopyTests
{
    private static readonly Guid LibraryId = Guid.CreateVersion7();
    private static readonly Guid EditionId = Guid.CreateVersion7();

    private static Copy Create(CopyDetails? details = null) =>
        Copy.Create(LibraryId, EditionId, details ?? new CopyDetails(), TestData.Now);

    [Fact]
    public void A_new_copy_is_unread_and_unsigned_by_default()
    {
        var copy = Create();

        Assert.Equal(LibraryId, copy.LibraryId);
        Assert.Equal(EditionId, copy.EditionId);
        Assert.Equal(ReadingStatus.Unread, copy.ReadingStatus);
        Assert.False(copy.IsSigned);
        Assert.Equal(TestData.Now, copy.CreatedAt);
    }

    [Fact]
    public void Signed_notes_are_kept_for_a_signed_copy()
    {
        var copy = Create(new CopyDetails { IsSigned = true, SignedNotes = " Inscribed 'To Jim' " });

        Assert.True(copy.IsSigned);
        Assert.Equal("Inscribed 'To Jim'", copy.SignedNotes);
    }

    [Fact]
    public void Signed_notes_are_cleared_when_the_copy_is_not_signed()
    {
        var copy = Create(new CopyDetails { IsSigned = true, SignedNotes = "Signed at the festival" });

        copy.Update(new CopyDetails { IsSigned = false, SignedNotes = "Signed at the festival" }, TestData.Now);

        Assert.False(copy.IsSigned);
        Assert.Null(copy.SignedNotes);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public void Rating_must_be_between_1_and_5(int rating)
    {
        var ex = Assert.Throws<DomainRuleException>(() => Create(new CopyDetails { PersonalRating = rating }));
        Assert.Equal("personalRating", ex.Field);
    }

    [Fact]
    public void A_copy_needs_a_library_and_an_edition()
    {
        Assert.Throws<DomainRuleException>(() => Copy.Create(Guid.Empty, EditionId, new CopyDetails(), TestData.Now));
        Assert.Throws<DomainRuleException>(() => Copy.Create(LibraryId, Guid.Empty, new CopyDetails(), TestData.Now));
    }

    [Fact]
    public void Keeps_a_purchase_price()
    {
        var copy = Create(new CopyDetails { PurchasePrice = new Money(24.99m, "usd") });

        Assert.Equal(new Money(24.99m, "USD"), copy.PurchasePrice);
    }

    [Fact]
    public void SetTags_replaces_the_tags_and_ignores_duplicates()
    {
        var copy = Create();
        var fantasy = Tag.Create(LibraryId, "Fantasy", TestData.Now);
        var classic = Tag.Create(LibraryId, "Classic", TestData.Now);
        var favourite = Tag.Create(LibraryId, "Favourite", TestData.Now);

        copy.SetTags([fantasy, classic, fantasy], TestData.Now);
        Assert.Equal([fantasy.Id, classic.Id], copy.Tags.Select(t => t.TagId));

        copy.SetTags([classic, favourite], TestData.Now);
        Assert.Equal([classic.Id, favourite.Id], copy.Tags.Select(t => t.TagId));
        Assert.All(copy.Tags, t => Assert.Equal(LibraryId, t.LibraryId));
    }

    [Fact]
    public void Tags_from_another_library_are_rejected()
    {
        var copy = Create();
        var foreign = Tag.Create(Guid.CreateVersion7(), "Fantasy", TestData.Now);

        var ex = Assert.Throws<DomainRuleException>(() => copy.SetTags([foreign], TestData.Now));
        Assert.Equal("tags", ex.Field);
    }

    [Fact]
    public void Moving_a_copy_to_the_trash_records_when_and_by_whom_and_keeps_everything_else()
    {
        var copy = Create(new CopyDetails { IsSigned = true, SignedNotes = "To Jim", PersonalNotes = "Lent once" });
        var user = Guid.CreateVersion7();
        var later = TestData.Now.AddDays(3);

        copy.MoveToTrash(user, later);

        Assert.True(copy.IsInTrash);
        Assert.Equal(later, copy.DeletedAt);
        Assert.Equal(user, copy.DeletedByUserId);
        Assert.Equal("To Jim", copy.SignedNotes);
        Assert.Equal("Lent once", copy.PersonalNotes);
    }

    [Fact]
    public void Restoring_clears_the_trash_marks_and_a_copy_can_only_be_trashed_or_restored_once_at_a_time()
    {
        var copy = Create();
        Assert.Throws<DomainRuleException>(() => copy.Restore(TestData.Now));

        copy.MoveToTrash(Guid.CreateVersion7(), TestData.Now);
        Assert.Throws<DomainRuleException>(() => copy.MoveToTrash(Guid.CreateVersion7(), TestData.Now));

        copy.Restore(TestData.Now.AddDays(1));
        Assert.False(copy.IsInTrash);
        Assert.Null(copy.DeletedAt);
        Assert.Null(copy.DeletedByUserId);
    }

    [Fact]
    public void Only_a_signed_copy_can_have_a_signature_image()
    {
        var unsigned = Create();
        var signed = Create(new CopyDetails { IsSigned = true });
        var image = Guid.NewGuid();

        Assert.Throws<DomainRuleException>(() => unsigned.SetSignatureImage(image, TestData.Now));
        signed.SetSignatureImage(image, TestData.Now);

        Assert.Null(unsigned.SignatureImageId);
        Assert.Equal(image, signed.SignatureImageId);
        signed.SetSignatureImage(null, TestData.Now);
        Assert.Null(signed.SignatureImageId);
    }

    [Fact]
    public void A_copy_cannot_be_marked_not_signed_while_it_has_a_signature_image()
    {
        var copy = Create(new CopyDetails { IsSigned = true, SignedNotes = "To Jim" });
        var image = Guid.NewGuid();
        copy.SetSignatureImage(image, TestData.Now);

        var error = Assert.Throws<DomainRuleException>(() => copy.Update(new CopyDetails { IsSigned = false }, TestData.Now));

        Assert.Equal("isSigned", error.Field);
        Assert.True(copy.IsSigned);
        Assert.Equal("To Jim", copy.SignedNotes);
        copy.Update(new CopyDetails { IsSigned = true, SignedNotes = "To Jim" }, TestData.Now); // still fine while signed
        Assert.Equal(image, copy.SignatureImageId);
    }
}
