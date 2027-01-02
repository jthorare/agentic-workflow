using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Tests.Graph.Blocks;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A workflow's 'board_card_move' step starts what the column starts, as a person's move does.</summary>
public sealed partial class BoardColumnBindingTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task A_workflows_move_sends_the_columns_skill_once_as_service_workflow()
    {
        var rig = await Rig.Start();
        await rig.SaveSkills(new BoardColumnSkill("fix-bug", ColumnSkillInput.Ticket));
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");
        var block = new BoardCardMoveBlock(WorkflowWriter(rig));
        var config = new JsonObject { ["cardId"] = card.Id.Value, ["column"] = Doing };

        var moved = await block.Execute(BlockFakes.Context(config), Token);
        await rig.CatchUp();
        var again = await block.Execute(BlockFakes.Context(config), Token);

        Assert.True(moved.IsSuccess, moved.IsError ? moved.Error.ToString() : null);
        Assert.True(moved.Value.Outputs["changed"]!.GetValue<bool>());
        Assert.False(again.Value.Outputs["changed"]!.GetValue<bool>());
        var sent = Assert.Single(rig.Columns.Sent);
        Assert.Equal((card.Id, "fix-bug"), (sent.Card, sent.Skill));
        var line = Assert.Single(rig.Harness.Boards.Slice.Store.Events, static e => e.Envelope.Type == EventTypes.BoardCardMoved);
        Assert.Equal("service:workflow", line.Envelope.Actor);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_workflows_move_starts_the_columns_workflow()
    {
        var rig = await Rig.Start();
        _ = (await rig.Bindings.Save(new SaveBoardBindingRequest(BoardCardsHarness.Bugs.Value, Doing, BoardBindingRules.EventEnter, "bug-to-pr"), Token)).Value;
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");

        var moved = await WorkflowWriter(rig).MoveCard(new BoardCardToMove(card.Id, Doing), Token);

        Assert.True(moved.IsSuccess, moved.IsError ? moved.Error.ToString() : null);
        _ = Assert.Single(rig.Starter.Started);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_workflow_neither_moves_nor_starts_a_hands_off_card()
    {
        var rig = await Rig.Start();
        await rig.SaveSkills(new BoardColumnSkill("fix-bug"));
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Mine", "ENG-12");
        using (rig.Harness.Boards.Human())
        {
            _ = (await rig.Cards.SetHandsOff(new BoardCardFlagging(card.Id, HandsOff: true), Token)).Value;
        }

        await rig.CatchUp();
        var refused = await WorkflowWriter(rig).MoveCard(new BoardCardToMove(card.Id, Doing), Token);

        Assert.Equal(SindriErrors.CardHandsOff.Code, refused.Error.Code);
        Assert.Empty(rig.Columns.Sent);
        Assert.Equal(0, rig.Harness.Count(EventTypes.BoardCardMoved));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_workflows_move_waits_for_the_views_and_still_starts_the_column()
    {
        var rig = await Rig.Start();
        await rig.SaveSkills(new BoardColumnSkill("fix-bug"));
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");
        var writer = BoardWriteBlocksTests.Writer(rig.Harness, rig.Gate, dispatcher: new BehindOnce(rig.Dispatcher));

        var moving = writer.MoveCard(new BoardCardToMove(card.Id, Doing), Token).AsTask();
        Assert.False(moving.IsCompleted);
        rig.Harness.Boards.Slice.Clock.Advance(TimeSpan.FromSeconds(1));
        var moved = await moving;

        Assert.True(moved.IsSuccess, moved.IsError ? moved.Error.ToString() : null);
        _ = Assert.Single(rig.Columns.Sent);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_second_try_keeps_the_run_that_the_first_try_queued()
    {
        var rig = await Rig.Start();
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");
        var left = QueuedRun(rig, card.Id, "To Do", "left");
        var entered = QueuedRun(rig, card.Id, Doing, "entered");
        rig.CardRuns.Add(left);
        var behind = new BehindOnce(rig.Dispatcher) { OnRefuse = () => rig.CardRuns.Add(entered) };

        var moving = BoardWriteBlocksTests.Writer(rig.Harness, rig.Gate, dispatcher: behind, runs: rig.CardRuns).MoveCard(new BoardCardToMove(card.Id, Doing), Token).AsTask();
        rig.Harness.Boards.Slice.Clock.Advance(TimeSpan.FromSeconds(1));

        Assert.True((await moving).IsSuccess);
        Assert.Equal(left.Id, Assert.Single(rig.CardRuns.Cancelled).Run);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_start_that_fails_after_the_move_says_that_the_move_is_made()
    {
        var rig = await Rig.Start();
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");

        var failed = await BoardWriteBlocksTests.Writer(rig.Harness, rig.Gate, dispatcher: new Stalled()).MoveCard(new BoardCardToMove(card.Id, Doing), Token);

        Assert.Equal(SindriErrors.ViewsStalled.Code, failed.Error.Code);
        Assert.Contains(failed.Error.Extensions!, static e => e.Key == "outcome" && e.Value.GetString() == "applied");   // the engine reads it and runs the step no second time
        Assert.Equal(1, rig.Harness.Count(EventTypes.BoardCardMoved));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Workflows_that_move_a_card_in_a_circle_stop_with_auto_move_off()
    {
        var rig = await Rig.Start();
        _ = (await rig.Bindings.Save(new SaveBoardBindingRequest(BoardCardsHarness.Bugs.Value, Doing, BoardBindingRules.EventEnter, "bug-to-pr"), Token)).Value;
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");
        var writer = WorkflowWriter(rig);

        foreach (var column in new[] { Doing, "To Do", Doing })
        {
            Assert.True((await writer.MoveCard(new BoardCardToMove(card.Id, column), Token)).IsSuccess);
            await rig.CatchUp();
        }

        _ = Assert.Single(rig.Starter.Started);
        Assert.Equal(1, rig.Harness.Count(EventTypes.BoardBindingSettled));   // the stop, which the card shows; a run that still works records none
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_workflow_does_not_bring_back_an_archived_card()
    {
        var rig = await Rig.Start();
        await rig.SaveSkills(new BoardColumnSkill("fix-bug"));
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Finished", "ENG-12");
        _ = (await rig.Cards.Move(new BoardCardMoving(card.Id, "To Do") { Archive = true }, Token)).Value;
        await rig.CatchUp();

        var refused = await WorkflowWriter(rig).MoveCard(new BoardCardToMove(card.Id, Doing), Token);

        Assert.Equal(SindriErrors.CardHandsOff.Code, refused.Error.Code);
        Assert.Empty(rig.Columns.Sent);
    }

    private static WorkflowRun QueuedRun(Rig rig, BoardCardId card, string column, string occurrence)
    {
        var trigger = new JsonObject { ["kind"] = "board_binding", ["event"] = BoardBindingRules.EventEnter, ["column"] = column, ["cardId"] = card.Value, ["payload"] = new JsonObject { ["cardId"] = card.Value } };
        return new WorkflowRun(
            WorkflowRunId.Of(WorkflowSlug.From("bug-to-pr"), 1, GraphOccurrence.Of(occurrence)), WorkflowId.From("WF-00000000000000000000000000000001"), 1, trigger.ToJsonString(),
            WorkflowRunStatus.Queued, Outputs: null, Error: null, ItemId: null, rig.Clock.GetUtcNow(), EndedAt: null);
    }

    private sealed class Stalled : IBoardBindingDispatcher
    {
        public ValueTask<Result<IReadOnlyList<WorkflowRunId>>> DispatchTransition(BoardBindingTransition transition, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(Results.Failure<IReadOnlyList<WorkflowRunId>>(SindriErrors.ViewsStalled.With("stalled")));
    }

    // the views are behind at the first transition, as they can be right after the move
    private sealed class BehindOnce(IBoardBindingDispatcher inner) : IBoardBindingDispatcher
    {
        private bool _asked;

        internal Action? OnRefuse { get; init; }

        public ValueTask<Result<IReadOnlyList<WorkflowRunId>>> DispatchTransition(BoardBindingTransition transition, CancellationToken cancellationToken = default)
        {
            if (_asked)
            {
                return inner.DispatchTransition(transition, cancellationToken);
            }

            _asked = true;
            OnRefuse?.Invoke();
            return ValueTask.FromResult(Results.Failure<IReadOnlyList<WorkflowRunId>>(SindriErrors.ViewsBehind.With("behind")));
        }
    }

    private static WorkflowBoardWriter WorkflowWriter(Rig rig) => BoardWriteBlocksTests.Writer(rig.Harness, rig.Gate, dispatcher: rig.Dispatcher);
}
