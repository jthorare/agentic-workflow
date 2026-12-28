using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Xunit;

namespace Aw.Sindri.Testing.Boards;

/// <summary>The contract every <c language="text">IBoardSettlePort</c> honours (boards spec REQ-9, REQ-10): a merged card loses its worktree and moves to the last column, a second call changes nothing, and every refusal has its code.</summary>
public abstract class BoardSettlePortContract
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>A fresh port over one card.</summary>
    /// <param name="seed">What the card, its PR, its worktree and the run look like.</param>
    /// <returns>The port, the run and the card.</returns>
    protected abstract ValueTask<BoardSettleFixture> Create(BoardSettleCase seed);

    /// <summary>The card's tree goes and the card moves.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_merged_card_loses_its_worktree_and_moves_to_the_last_column()
    {
        var f = await Create(new BoardSettleCase());

        var settled = await f.Port.Settle(f.Run, f.Card, Token);

        Expect.True(settled.IsSuccess);
        Expect.Equal(f.Card, settled.Value.Card);
        Expect.Equal(f.LastColumn, settled.Value.Column);
        Expect.True(settled.Value.Changed);
        _ = Expect.Only(settled.Value.Removed);
    }

    /// <summary>A delivery that comes twice is one settle.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Settling_a_settled_card_changes_nothing()
    {
        var f = await Create(new BoardSettleCase());
        _ = (await f.Port.Settle(f.Run, f.Card, Token)).Value;

        var again = await f.Port.Settle(f.Run, f.Card, Token);

        Expect.True(again.IsSuccess);
        Expect.Equal(f.LastColumn, again.Value.Column);
        Expect.True(!again.Value.Changed);
        Expect.Equal(0, again.Value.Removed.Count);
    }

    /// <summary>A run without the owner's say settles nothing.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public Task A_run_that_may_not_settle_is_snd_auth_002() => Refused(new BoardSettleCase(Authorized: false), SindriErrors.AuthRefused.Code);

    /// <summary>REQ-9.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public Task A_hands_off_card_is_snd_board_003() => Refused(new BoardSettleCase(HandsOff: true), SindriErrors.CardHandsOff.Code);

    /// <summary>A PR that closed without a merge settles nothing.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public Task A_card_whose_pr_is_not_merged_is_snd_graph_102() => Refused(new BoardSettleCase(Merged: false), SindriErrors.GraphBlockFailed.Code);

    /// <summary>REQ-10: never forced.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_dirty_worktree_stays_and_is_named_and_the_card_moves()
    {
        var f = await Create(new BoardSettleCase(Dirty: true));

        var settled = await f.Port.Settle(f.Run, f.Card, Token);

        Expect.True(settled.IsSuccess);
        Expect.Equal(f.LastColumn, settled.Value.Column);
        Expect.Equal(0, settled.Value.Removed.Count);
        _ = Expect.Only(settled.Value.Kept);
    }

    /// <summary>A card nobody recorded.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task An_unknown_card_is_snd_card_404()
    {
        var f = await Create(new BoardSettleCase());

        var refused = await f.Port.Settle(f.Run, BoardCardId.From("card-nobody-made"), Token);

        Expect.True(refused.IsError);
        Expect.Equal(SindriErrors.CardNotFound.Code, refused.Error.Code);
    }

    private async Task Refused(BoardSettleCase seed, string code)
    {
        var f = await Create(seed);

        var refused = await f.Port.Settle(f.Run, f.Card, Token);

        Expect.True(refused.IsError);
        Expect.Equal(code, refused.Error.Code);
    }
}
