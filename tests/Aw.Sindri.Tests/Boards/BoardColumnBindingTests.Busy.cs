using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A second card in a column whose workflow runs: it waits its turn, or the card says why nothing started (issue 6927).</summary>
public sealed partial class BoardColumnBindingTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task A_workflow_without_a_concurrency_waits_its_turn_for_a_second_card()
    {
        var (rig, _, _) = await AutoMoveRig();

        Assert.Equal(GraphConcurrency.Queue, Assert.Single(rig.Starter.Started).Request.Concurrency);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_card_whose_run_was_skipped_says_nothing_started()
    {
        var (rig, _, _) = await AutoMoveRig();
        var second = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Another crash", "ENG-13");
        rig.Starter.Busy = true;

        await HumanMove(rig, second.Id, "In Progress");

        var card = (await rig.Harness.Detail(second.Id)).Card;
        Assert.Equal(BoardAutoMoveReasons.WorkflowBusy, card.AutoMove?.Reason);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_card_that_leaves_the_column_before_its_turn_is_not_worked_later()
    {
        var (rig, card, run) = await AutoMoveRig();
        _ = (await rig.Runs.SetStatus(run, WorkflowRunStatus.Queued, outputs: null, error: null, Token)).Value;
        var runs = new FakeCardRuns();
        runs.Add((await rig.Runs.Get(run, Token)).Value);
        var current = (await rig.Harness.Detail(card.Id)).Card;

        using (rig.Harness.Boards.Human())
        {
            var move = new MoveBoardCardService(rig.Gate, rig.Cards, rig.Harness.Boards.Slice.Callers, rig.Dispatcher, runs);
            Assert.True((await move.Handle(new MoveBoardCardRequest(card.Id.Value, "To Do", current.Version), Token)).IsSuccess);
        }

        Assert.Equal(run, Assert.Single(runs.Cancelled).Run);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_card_that_left_without_a_dispatch_and_comes_back_has_one_waiting_run()
    {
        var (rig, card, run) = await AutoMoveRig();
        _ = (await rig.Runs.SetStatus(run, WorkflowRunStatus.Queued, outputs: null, error: null, Token)).Value;
        var runs = new FakeCardRuns();
        runs.Add((await rig.Runs.Get(run, Token)).Value);
        var current = (await rig.Harness.Detail(card.Id)).Card;
        var synced = (await rig.Cards.Move(new BoardCardMoving(card.Id, "To Do", current.Version), Token)).Value.Card;
        await rig.CatchUp();   // the views have the sync's move before the person moves the card again
        var started = rig.Starter.Started.Count;

        using (rig.Harness.Boards.Human())
        {
            var move = new MoveBoardCardService(rig.Gate, rig.Cards, rig.Harness.Boards.Slice.Callers, rig.Dispatcher, runs);
            Assert.True((await move.Handle(new MoveBoardCardRequest(card.Id.Value, "In Progress", synced.Version), Token)).IsSuccess);
        }

        // why: the old run carries the card's old version, so its success would no longer move the card: it goes and a new one takes its turn
        Assert.Equal(run, Assert.Single(runs.Cancelled).Run);
        Assert.Equal(started + 1, rig.Starter.Started.Count);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_cancel_that_fails_never_stops_the_new_columns_start()
    {
        var (rig, card, run) = await AutoMoveRig();
        _ = (await rig.Runs.SetStatus(run, WorkflowRunStatus.Queued, outputs: null, error: null, Token)).Value;
        var runs = new FakeCardRuns();
        runs.Add((await rig.Runs.Get(run, Token)).Value);
        runs.Failing[run] = SindriErrors.NotRunning.With("no lease");
        var current = (await rig.Harness.Detail(card.Id)).Card;
        var synced = (await rig.Cards.Move(new BoardCardMoving(card.Id, "To Do", current.Version), Token)).Value.Card;
        await rig.CatchUp();   // the views have the sync's move before the person moves the card again
        var started = rig.Starter.Started.Count;

        using (rig.Harness.Boards.Human())
        {
            var move = new MoveBoardCardService(rig.Gate, rig.Cards, rig.Harness.Boards.Slice.Callers, rig.Dispatcher, runs);
            Assert.True((await move.Handle(new MoveBoardCardRequest(card.Id.Value, "In Progress", synced.Version), Token)).IsSuccess);
        }

        Assert.Equal(started + 1, rig.Starter.Started.Count);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_card_moved_out_and_back_while_its_run_works_does_not_wait_behind_itself()
    {
        var (rig, card, run) = await AutoMoveRig();
        rig.CardRuns.Add((await rig.Runs.Get(run, Token)).Value);

        await HumanMove(rig, card.Id, "To Do");
        await HumanMove(rig, card.Id, "In Progress");

        _ = Assert.Single(rig.Starter.Started);
    }
}
