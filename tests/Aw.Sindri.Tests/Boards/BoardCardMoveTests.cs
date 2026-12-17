using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// Card moves (boards spec REQ-9; BoardConcurrencyFixed.tla, where an automated move is MoveCheck and MoveApply): the owner's move waits for an automated move in flight on
/// the card, automation never moves a hands-off card, and one card version is written once, whatever the write.
/// </summary>
public sealed class BoardCardMoveTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>TypeOK: cardLock has one holder. The owner's move lands after the automated move it raced, and is the one that stays.</summary>
    [Fact, Trait("Lane", "unit")]
    public async Task A_manual_move_racing_an_automated_one_waits_for_it_and_lands_last()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        using var human = rig.H.Boards.Human();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var automated = rig.Gate.Automated(card, async (row, ct) =>
        {
            entered.SetResult();
            await release.Task;   // the step's own work (a tracker write) sits here, with the card's lock held
            return await rig.H.Cards().Move(new BoardCardMoving(row.Id, "In Review", row.Version, Automated: true), ct);
        }, Token).AsTask();
        await entered.Task;
        var manual = rig.Move().Handle(new MoveBoardCardRequest(card.Value, "done"), Token).AsTask();
        var waited = !manual.IsCompleted;
        release.SetResult();
        var auto = await automated;
        var mine = await manual;

        Assert.True(waited);
        Assert.Equal(("In Review", 2L), (auto.Value.Card.Column, auto.Value.Card.Version));
        Assert.Equal(("Done", 3L, true), (mine.Value.Card.Column, mine.Value.Card.Version, mine.Value.Changed));
        Assert.Equal("Done", (await rig.Row(card)).Column);
        Assert.Equal([BoardCardChange.Added, BoardCardChange.Moved, BoardCardChange.Moved], (await rig.H.Detail(card)).History.Select(static l => l.Change));
    }

    /// <summary>NoAutoMoveWhenHandsOff: through the gate and at the writer, automation does not move a hands-off card; the owner still may.</summary>
    [Fact, Trait("Lane", "unit")]
    public async Task Automation_never_moves_a_hands_off_card_and_the_owner_still_may()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        using var human = rig.H.Boards.Human();
        _ = (await rig.HandsOff().Handle(new SetBoardCardHandsOffRequest(card.Value, On: true), Token)).Value;

        var gated = await rig.Gate.Automated(card, (row, ct) => rig.H.Cards().Move(new BoardCardMoving(row.Id, "Done", Automated: true), ct), Token);
        var direct = await rig.H.Cards().Move(new BoardCardMoving(card, "Done", Automated: true), Token);
        var owner = await rig.Move().Handle(new MoveBoardCardRequest(card.Value, "Done"), Token);

        Assert.Equal(("SND-BOARD-003", "SND-BOARD-003"), (gated.Error.Code, direct.Error.Code));
        Assert.Contains("hands-off " + card.Value + " --off", direct.Error.Message, StringComparison.Ordinal);
        Assert.Equal(("Done", true, 3L), (owner.Value.Card.Column, owner.Value.Card.HandsOff, owner.Value.Card.Version));
        Assert.Equal(1, rig.H.Count(EventTypes.BoardCardMoved));
    }

    /// <summary>
    /// NoAutoMoveWhenHandsOff with no lock at all: an automated move that read the card before a hands-off flag was folded loses the version to the flag, reads again and is
    /// refused. The shared version key is what holds here, so the invariant does not rest on the lock alone.
    /// </summary>
    [Fact, Trait("Lane", "unit")]
    public async Task An_automated_move_that_read_the_card_before_hands_off_landed_loses_the_version_and_is_refused()
    {
        var h = await BoardCardsHarness.Start();
        var card = (await h.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Local("a"), "Card a"), Token)).Value.Card.Id;
        _ = await h.AllCards();   // the views hold the card at version 1
        _ = (await h.Cards().SetHandsOff(new BoardCardFlagging(card, HandsOff: true), Token)).Value;   // recorded at version 2, not folded yet

        var moved = await h.Lagging(waits: 1).Move(new BoardCardMoving(card, "Done", Automated: true), Token);   // its first read still sees version 1, hands-off off

        Assert.Equal(SindriErrors.CardHandsOff.Code, moved.Error.Code);
        Assert.Equal((0, 1), (h.Count(EventTypes.BoardCardMoved), h.Count(EventTypes.BoardCardFlagsSet)));
        Assert.Equal(("To Do", true, 2L), ((await h.Detail(card)).Card.Column, (await h.Detail(card)).Card.HandsOff, (await h.Detail(card)).Card.Version));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task One_card_version_is_written_once_whatever_the_write_so_a_move_that_raced_a_reopen_takes_the_next()
    {
        var h = await BoardCardsHarness.Start();
        var card = (await h.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Local("a"), "Card a"), Token)).Value.Card.Id;
        _ = await h.AllCards();
        var reopened = (await h.Cards().Reopen(new BoardCardReopening(card, "Came back"), Token)).Value;   // version 2, not folded yet

        var moved = (await h.Lagging(waits: 1).Move(new BoardCardMoving(card, "In Review"), Token)).Value;   // read version 1, asked for 2, lost it, read again
        var detail = await h.Detail(card);

        Assert.Equal((2L, 3L, true), (reopened.Card.Version, moved.Card.Version, moved.Changed));
        Assert.Equal(("In Review", 3L, "Came back"), (detail.Card.Column, detail.Card.Version, detail.Card.Reopened?.Reason));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_move_names_a_column_of_the_board_ignoring_case_and_the_same_column_writes_nothing()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        using var human = rig.H.Boards.Human();

        var moved = await rig.Move().Handle(new MoveBoardCardRequest(card.Value, " in review "), Token);
        var same = await rig.Move().Handle(new MoveBoardCardRequest(card.Value, "In Review"), Token);
        var unknown = await rig.Move().Handle(new MoveBoardCardRequest(card.Value, "Shipped"), Token);

        Assert.Equal(("In Review", 2L, true), (moved.Value.Card.Column, moved.Value.Card.Version, moved.Value.Changed));
        Assert.True(moved.Value.Accepted.Sequence > 0);
        Assert.Equal((false, 2L, 0L), (same.Value.Changed, same.Value.Card.Version, same.Value.Accepted.Sequence));
        Assert.Equal(SindriErrors.InvalidInput.Code, unknown.Error.Code);
        Assert.Contains("To Do, In Progress, Drafts, In Review, Done", unknown.Error.Message, StringComparison.Ordinal);
        Assert.Equal(1, rig.H.Count(EventTypes.BoardCardMoved));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("Done", "Done")]
    [InlineData(" done ", "Done")]
    [InlineData("IN PROGRESS", "In Progress")]
    [InlineData("Shipped", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void The_column_rule_matches_a_board_column_ignoring_case_and_outer_spaces(string? typed, string? expected)
    {
        Assert.Equal(expected, BoardCardRules.Column(DefaultBoard.Columns, typed));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Without_the_lease_nothing_is_written()
    {
        var h = await BoardCardsHarness.Start();
        var card = (await h.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Local("a"), "Card a"), Token)).Value.Card.Id;
        h.Boards.Slice.Held.Clear();

        Result<BoardCardWritten> flag = await h.Cards().SetHandsOff(new BoardCardFlagging(card, HandsOff: true), Token);
        Result<BoardCardWritten> move = await h.Cards().Move(new BoardCardMoving(card, "Done"), Token);

        Assert.Equal((SindriErrors.NotRunning.Code, SindriErrors.NotRunning.Code), (flag.Error.Code, move.Error.Code));
    }
}
