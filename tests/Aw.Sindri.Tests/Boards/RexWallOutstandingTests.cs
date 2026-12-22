using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Which Rex Wall moves a board still has to undo (issue 5537): folded from its <c lang="text">rex.wall.synced</c> events.</summary>
public sealed class RexWallOutstandingTests
{
    private static RexWallMove Move(string block, string source = "sess-a") => new(block, source, "win-" + block, "sess-wall");

    private static RexWallSynced Event(string code, params RexWallMove[] moved) => new("brd-1", code, 0, 0) { Moved = moved };

    [Fact, Trait("Lane", "unit")]
    public void A_move_recorded_before_the_sync_and_again_after_it_is_one_outstanding_move() =>
        Assert.Equal([Move("b1")], RexWallOutstanding.Fold([Event(RexWallOutstanding.MovingCode, Move("b1")), Event("ok", Move("b1"))]));

    [Fact, Trait("Lane", "unit")]
    public void A_block_moved_twice_keeps_the_first_origin() =>
        Assert.Equal([Move("b1", "sess-a")], RexWallOutstanding.Fold([Event("ok", Move("b1", "sess-a")), Event("ok", Move("b1", "sess-b"))]));

    [Fact, Trait("Lane", "unit")]
    public void A_restore_removes_only_the_blocks_it_names() =>
        Assert.Equal([Move("b2")], RexWallOutstanding.Fold([Event("ok", Move("b1"), Move("b2")), Event(RexWallOutstanding.RestoredCode, Move("b1"))]));

    [Fact, Trait("Lane", "unit")]
    public void A_block_moved_again_after_a_restore_is_outstanding_again() =>
        Assert.Equal([Move("b1", "sess-c")], RexWallOutstanding.Fold([Event("ok", Move("b1")), Event(RexWallOutstanding.RestoredCode, Move("b1")), Event("ok", Move("b1", "sess-c"))]));
}
