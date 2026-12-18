using Verso.Domain.Libraries;

namespace Verso.Domain.Tests;

public class DuplicateDismissalTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_pair_is_stored_with_the_smaller_id_first_whichever_way_round_it_is_given()
    {
        var low = new Guid("00000000-0000-0000-0000-000000000001");
        var high = new Guid("00000000-0000-0000-0000-000000000002");
        var library = Guid.NewGuid();
        var user = Guid.NewGuid();

        var one = DuplicateDismissal.Create(library, high, low, user, Now);
        var other = DuplicateDismissal.Create(library, low, high, user, Now);

        Assert.Equal((low, high), (one.CopyAId, one.CopyBId));
        Assert.Equal((one.CopyAId, one.CopyBId), (other.CopyAId, other.CopyBId));
        Assert.Equal((library, user, Now), (one.LibraryId, one.DismissedByUserId, one.DismissedAt));
    }

    [Fact]
    public void A_copy_cannot_be_paired_with_itself()
    {
        var id = Guid.NewGuid();

        Assert.Throws<ArgumentException>(() => DuplicateDismissal.Create(Guid.NewGuid(), id, id, Guid.NewGuid(), Now));
    }
}
