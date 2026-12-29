using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Tests.Boards;

[Lane(TestLane.Integration)]
public sealed class BoardSettlerAutoMoveTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_merge_event_leaves_the_card_and_its_worktree_when_auto_move_is_off()
    {
        using var rig = await BoardSettleRig.Start();
        await rig.Activate();
        var card = await rig.Card();
        await rig.AutoMoveOff(card);
        var tree = await rig.Tree();

        var run = await rig.Run(BoardSettleRig.PullEvent());
        var settled = await rig.Settle(run, card);

        Assert.True(settled.IsSuccess, settled.IsError ? settled.Error.ToString() : null);
        Assert.False(settled.Value.Changed);
        Assert.Equal("Auto-move is off", settled.Value.Note);
        Assert.Equal(0, rig.Moves);
        var row = await rig.Cards.Row(card);
        Assert.False(row.Archived);
        Assert.True(Directory.Exists(tree.Path));
    }

    [Fact]
    public async Task A_merge_event_leaves_the_card_when_auto_move_is_switched_off_while_the_event_runs()
    {
        using var rig = await BoardSettleRig.Start();
        await rig.Activate();
        var card = await rig.Card();
        var tree = await rig.Tree();

        Task? off = null;
        rig.Pulls.Reading = () => off = rig.AutoMoveOff(card);
        var run = await rig.Run(BoardSettleRig.PullEvent());
        var settled = await rig.Settle(run, card);
        if (off is not null)
        {
            await off;
        }

        Assert.True(settled.IsSuccess, settled.IsError ? settled.Error.ToString() : null);
        Assert.False(settled.Value.Changed);
        Assert.Equal("Auto-move is off", settled.Value.Note);
        Assert.Equal(0, rig.Moves);
        var row = await rig.Cards.Row(card);
        Assert.False(row.Archived);
        Assert.True(Directory.Exists(tree.Path));
    }

    [Fact]
    public async Task A_persons_start_still_settles_the_card_when_auto_move_is_off()
    {
        using var rig = await BoardSettleRig.Start();
        await rig.Activate();
        var card = await rig.Card();
        await rig.AutoMoveOff(card);
        _ = await rig.Tree();

        var manualRun = await rig.Run(BoardSettleRig.ManualStart(card));
        var manual = await rig.Settle(manualRun, card);

        Assert.True(manual.IsSuccess, manual.IsError ? manual.Error.ToString() : null);
        Assert.Equal("Done", manual.Value.Column);

        var card2 = await rig.Card("b", "acme/api#43");
        await rig.AutoMoveOff(card2);
        var rerunRun = await rig.Run(BoardSettleRig.Rerun(BoardSettleRig.PullEvent(BoardSettleRig.OtherPr), "human:cli"));
        var rerun = await rig.Settle(rerunRun, card2);

        Assert.True(rerun.IsSuccess, rerun.IsError ? rerun.Error.ToString() : null);
        Assert.Equal("Done", rerun.Value.Column);
    }

    [Fact]
    public async Task A_merge_event_for_an_unknown_pr_returns_null_when_auto_move_is_off()
    {
        using var rig = await BoardSettleRig.Start();
        await rig.Activate();
        var card = await rig.Card();
        await rig.AutoMoveOff(card);
        _ = await rig.Tree();

        var run = await rig.Run(BoardSettleRig.PullEvent());
        var settled = await rig.Settler().SettleByPr(run, "acme/api#999", Token);

        Assert.True(settled.IsSuccess, settled.IsError ? settled.Error.ToString() : null);
        Assert.Null(settled.Value);
    }

    [Fact]
    public async Task A_card_whose_board_has_no_row_is_not_held_by_auto_move()
    {
        using var rig = await BoardSettleRig.Start();
        var card = await rig.Card();
        var row = await rig.Cards.Row(card);
        var lookup = new BoardSettleLookup(rig.Cards.H.Boards.Views.Views, rig.Cards.H.Boards.Slice.Store, rig.Cards.H.Progress());

        var off = await lookup.AutoMoveIsOff(row with { Board = BoardId.From("brd-gone") }, Token);

        Assert.True(off.IsSuccess, off.IsError ? off.Error.ToString() : null);
        Assert.False(off.Value);
    }
}
