using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// Auto-move (issue 5567): a run that a binding started and that succeeded moves its card to the binding's outcome column once, also when the
/// step runs twice or after a restart; the person's move, hands-off or binding edit during the run wins; a run that did not succeed moves nothing.
/// </summary>
public sealed partial class BoardColumnBindingTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task Succeeded_bound_run_moves_the_card_once_and_starts_the_next_column_workflow()
    {
        var (rig, card, run) = await AutoMoveRig();
        Assert.True((await rig.Bindings.Save(new SaveBoardBindingRequest(BoardCardsHarness.Bugs.Value, "In Review", BoardBindingRules.EventEnter, "bug-to-pr"), Token)).IsSuccess);
        await rig.CatchUp();
        await End(rig, run, WorkflowRunStatus.Succeeded);

        var first = await rig.Outcomes.Settle(run, Token);
        await rig.CatchUp();
        var again = await rig.Outcomes.Settle(run, Token);   // a Temporal retry of the finish step

        Assert.True(first.IsSuccess && first.Value);
        Assert.True(again.IsSuccess && !again.Value);
        Assert.Equal("In Review", (await rig.Harness.Detail(card.Id)).Card.Column);
        Assert.Equal(2, rig.Starter.Started.Count);   // the move entered In Review, whose binding started its workflow once
        Assert.Equal(BoardRunOutcomeRules.Moved, (await Decision(rig, run))?.Reason);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_run_that_ended_before_a_restart_moves_its_card_once_in_the_pass_after_it()
    {
        var (rig, card, run) = await AutoMoveRig();
        await End(rig, run, WorkflowRunStatus.Succeeded);
        await rig.Restart();   // serve stopped between the run's end and the move

        var pass = await rig.Outcomes.SettleEnded(Token);
        await rig.CatchUp();
        await rig.Restart();
        var next = await rig.Outcomes.SettleEnded(Token);

        Assert.Equal(1, pass.Value);
        Assert.Equal(0, next.Value);
        Assert.Equal("In Review", (await rig.Harness.Detail(card.Id)).Card.Column);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_card_the_person_moved_during_the_run_stays_where_they_put_it()
    {
        var (rig, card, run) = await AutoMoveRig();
        await HumanMove(rig, card.Id, "To Do");
        await HumanMove(rig, card.Id, "In Progress");   // back in the bound column: a new run, and the old one must not move the card
        await End(rig, run, WorkflowRunStatus.Succeeded);

        var settled = await rig.Outcomes.Settle(run, Token);

        Assert.True(settled.IsSuccess && !settled.Value);
        Assert.Equal("In Progress", (await rig.Harness.Detail(card.Id)).Card.Column);
        Assert.Equal(BoardRunOutcomeRules.CardChanged, (await Decision(rig, run))?.Reason);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Hands_off_set_during_the_run_keeps_the_card_also_after_it_is_turned_off_again()
    {
        var (rig, card, run) = await AutoMoveRig();
        var current = (await rig.Harness.Detail(card.Id)).Card;
        var flagged = (await rig.Cards.SetHandsOff(new BoardCardFlagging(card.Id, HandsOff: true, current.Version), Token)).Value;
        await rig.CatchUp();
        await End(rig, run, WorkflowRunStatus.Succeeded);

        var settled = await rig.Outcomes.Settle(run, Token);
        _ = (await rig.Cards.SetHandsOff(new BoardCardFlagging(card.Id, HandsOff: false, flagged.Card.Version), Token)).Value;
        await rig.CatchUp();
        var later = await rig.Outcomes.Settle(run, Token);

        Assert.True(settled.IsSuccess && !settled.Value);
        Assert.True(later.IsSuccess && !later.Value);
        Assert.Equal("In Progress", (await rig.Harness.Detail(card.Id)).Card.Column);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(WorkflowRunStatus.Failed)]
    [InlineData(WorkflowRunStatus.Cancelled)]
    public async Task A_run_that_did_not_succeed_moves_nothing(WorkflowRunStatus status)
    {
        var (rig, card, run) = await AutoMoveRig();
        await End(rig, run, status);

        var settled = await rig.Outcomes.Settle(run, Token);
        var pass = await rig.Outcomes.SettleEnded(Token);

        Assert.True(settled.IsSuccess && !settled.Value);
        Assert.Equal(0, pass.Value);
        Assert.Equal("In Progress", (await rig.Harness.Detail(card.Id)).Card.Column);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_binding_edited_during_the_run_keeps_the_card()
    {
        var (rig, card, run) = await AutoMoveRig();
        Assert.True((await rig.Bindings.Save(new SaveBoardBindingRequest(BoardCardsHarness.Bugs.Value, "In Progress", BoardBindingRules.EventEnter, "bug-to-pr", OutcomeDestination: "Done"), Token)).IsSuccess);
        await rig.CatchUp();
        await End(rig, run, WorkflowRunStatus.Succeeded);

        var settled = await rig.Outcomes.Settle(run, Token);

        Assert.True(settled.IsSuccess && !settled.Value);
        Assert.Equal("In Progress", (await rig.Harness.Detail(card.Id)).Card.Column);
        Assert.Equal(BoardRunOutcomeRules.BindingChanged, (await Decision(rig, run))?.Reason);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_run_still_going_is_left_alone_and_settles_when_it_ends()
    {
        var (rig, card, run) = await AutoMoveRig();

        var early = await rig.Outcomes.Settle(run, Token);
        await End(rig, run, WorkflowRunStatus.Succeeded);
        var ended = await rig.Outcomes.Settle(run, Token);

        Assert.True(early.IsSuccess && !early.Value);
        Assert.True(ended.IsSuccess && ended.Value);
        Assert.Equal("In Review", (await rig.Harness.Detail(card.Id)).Card.Column);
    }

    // A board with Auto-move on, a binding 'enter In Progress -> bug-to-pr, then In Review', and a card the person moved into In Progress: its run.
    private static async Task<(Rig Rig, BoardCardRow Card, WorkflowRunId Run)> AutoMoveRig()
    {
        var rig = await Rig.Start();
        Assert.True((await rig.Bindings.Save(new SaveBoardBindingRequest(BoardCardsHarness.Bugs.Value, "In Progress", BoardBindingRules.EventEnter, "bug-to-pr", OutcomeDestination: "In Review"), Token)).IsSuccess);
        Assert.True((await rig.Bindings.SetAutoMove(new SetBoardSettingsRequest(BoardCardsHarness.Bugs.Value, AutoMove: true), Token)).IsSuccess);
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");
        await HumanMove(rig, card.Id, "In Progress");
        var (_, run) = Assert.Single(rig.Starter.Started);
        return (rig, card, run);
    }

    private static async Task HumanMove(Rig rig, Core.Ids.BoardCardId card, string column)
    {
        var current = (await rig.Harness.Detail(card)).Card;
        using (rig.Harness.Boards.Human())
        {
            var move = new MoveBoardCardService(rig.Gate, rig.Cards, rig.Harness.Boards.Slice.Callers, rig.Dispatcher);
            Assert.True((await move.Handle(new MoveBoardCardRequest(card.Value, column, current.Version), Token)).IsSuccess);
        }

        await rig.CatchUp();
    }

    // The run ends: its row, and the 'workflow.run.finished' event the finish step mirrors into the ledger (cancelled has its own event).
    private static async Task End(Rig rig, WorkflowRunId run, WorkflowRunStatus status)
    {
        _ = (await rig.Runs.SetStatus(run, status, outputs: null, error: null, Token)).Value;
        var slice = rig.Harness.Boards.Slice;
        if (status != WorkflowRunStatus.Cancelled)
        {
            var name = status == WorkflowRunStatus.Succeeded ? "succeeded" : "failed";
            var entry = slice.Events.Entry(EventTypes.WorkflowRunFinished, new WorkflowRunFinishedPayload(run, name, Error: null, "test", WorkflowRunMode.Live), $"{EventTypes.WorkflowRunFinished}:{run.Value}");
            _ = (await slice.Store.Append(entry, slice.Held.Current!, Token)).Value;
        }

        await rig.CatchUp();
    }

    private static async Task<BoardBindingSettled?> Decision(Rig rig, WorkflowRunId run)
    {
        var slice = rig.Harness.Boards.Slice;
        var recorded = (await slice.Store.ByKey(BoardRunOutcomeRules.Key(run.Value), Token)).Value;
        return recorded is null ? null : slice.Events.Payload<BoardBindingSettled>(recorded).Value;
    }
}
