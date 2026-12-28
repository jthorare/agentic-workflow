using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// 'linear_move_state' through the real port (boards spec REQ-9, REQ-10): which issue it moves, the write grant it keeps, and its races with hands-off on the real card gate
/// (BoardConcurrencyFixed.tla, NoAutoMoveWhenHandsOff).
/// </summary>
[Lane(TestLane.Unit)]
public sealed class LinearStateMoverTests
{
    /// <summary>The check and the write are one step: hands-off waits for the move in flight, and the next move is refused.</summary>
    [Fact]
    public async Task Hands_off_racing_a_move_lands_after_it_and_refuses_the_next()
    {
        var rig = await LinearStateRig.Start();
        var card = await rig.Card();
        var run = await rig.RunFor(card);
        var (entered, release) = rig.Grant.PauseNext();

        var move = rig.Move(run, "In Review").AsTask();
        await entered;   // the move holds the card's lock and has sent nothing yet
        var handsOff = rig.HandsOff(card);
        var waited = !handsOff.IsCompleted;
        var flagWhileMoving = (await rig.Cards.Row(card)).HandsOff;
        release();
        var moved = await move;
        var on = await handsOff;
        var next = await rig.Move(run, "Done");

        Assert.True(waited);
        Assert.False(flagWhileMoving);
        Assert.True(moved.Value.Moved);
        Assert.True(on.Value.Card.HandsOff);
        Assert.Equal(SindriErrors.CardHandsOff.Code, next.Error.Code);
        Assert.Equal((LinearStateRig.Review, 1), (rig.InLinear, rig.Sent));
    }

    /// <summary>Whichever takes the lock first, a move is sent only when it was admitted before hands-off.</summary>
    [Fact]
    public async Task Hands_off_and_a_move_started_together_never_send_a_refused_move()
    {
        for (var round = 0; round < 20; round++)
        {
            var rig = await LinearStateRig.Start();
            var card = await rig.Card();
            var run = await rig.RunFor(card);
            var go = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            var handsOff = Task.Run(async () =>
            {
                await go.Task;
                return await rig.HandsOff(card);
            }, TestContext.Current.CancellationToken);
            var move = Task.Run(async () =>
            {
                await go.Task;
                return await rig.Move(run, "In Review");
            }, TestContext.Current.CancellationToken);
            go.SetResult();
            var (on, moved) = (await handsOff, await move);

            Assert.True(on.Value.Card.HandsOff);
            Assert.True(moved.IsSuccess || moved.Error.Code == SindriErrors.CardHandsOff.Code, moved.IsError ? moved.Error.ToString() : null);
            Assert.Equal(moved.IsSuccess ? 1 : 0, rig.Sent);
        }
    }

    [Fact]
    public async Task The_write_runs_as_the_workflow_service_and_a_refused_grant_sends_nothing()
    {
        var rig = await LinearStateRig.Start();
        rig.Grant.Off("SND-LINEAR-002");

        var refused = await rig.Move(await rig.RunFor(await rig.Card()), "In Review");

        Assert.Equal("SND-LINEAR-002", refused.Error.Code);
        Assert.Equal(CallerClass.Service, Assert.Single(rig.Grant.Callers));
        Assert.Equal(0, rig.Sent);
        Assert.Null(rig.Cards.H.Boards.Slice.Callers.Current);
    }

    [Fact]
    public async Task A_key_that_now_names_another_issue_is_refused()
    {
        var rig = await LinearStateRig.Start();
        var card = await rig.Card(BoardCardsHarness.OtherIssue);

        var refused = await rig.Move(await rig.RunFor(card), "In Review");

        Assert.Equal(SindriErrors.GraphBlockFailed.Code, refused.Error.Code);
        Assert.Contains("another Linear issue", refused.Error.Message, StringComparison.Ordinal);
        Assert.Empty(rig.Writes.Calls);
    }

    [Fact]
    public async Task A_card_with_no_linear_issue_and_an_issue_linear_removed_are_refused()
    {
        var rig = await LinearStateRig.Start();
        var local = await rig.Move(await rig.RunFor(await rig.Cards.Card("a"), 1), "In Review");
        rig.RemovedInLinear();
        var removed = await rig.Move(await rig.RunFor(await rig.Card(), 2), "In Review");

        Assert.Contains("has no Linear issue", local.Error.Message, StringComparison.Ordinal);
        Assert.Contains("Sindri has no Linear issue ENG-12", removed.Error.Message, StringComparison.Ordinal);
        Assert.Empty(rig.Writes.Calls);
    }

    [Fact]
    public async Task A_run_nobody_recorded_is_snd_graph_101()
    {
        var rig = await LinearStateRig.Start();

        var refused = await rig.Move(WorkflowRunId.From("board-plan-build@1:99"), "In Review");

        Assert.Equal(SindriErrors.GraphRunNotFound.Code, refused.Error.Code);
    }

    [Fact]
    public async Task An_unpicked_team_returns_SND_LINEAR_003_and_empty_states_lists_the_sync_fix()
    {
        var unpickedRig = await LinearStateRig.Start();
        unpickedRig.WithTeamUnpicked();
        var unpicked = await unpickedRig.Move(await unpickedRig.RunFor(await unpickedRig.Card()), "In Review");

        Assert.Equal("SND-LINEAR-003", unpicked.Error.Code);
        Assert.Empty(unpickedRig.Writes.Calls);

        var emptyRig = await LinearStateRig.Start();
        emptyRig.WithEmptyStates();
        var empty = await emptyRig.Move(await emptyRig.RunFor(await emptyRig.Card()), "In Review");

        Assert.Equal(SindriErrors.GraphBlockFailed.Code, empty.Error.Code);
        Assert.Contains("no states stored", empty.Error.Message, StringComparison.Ordinal);
        Assert.Empty(emptyRig.Writes.Calls);
    }

    [Fact]
    public async Task Pre_read_errors_leave_no_seenStateId_so_a_rerun_after_sync_does_not_conflict()
    {
        var rig = await LinearStateRig.Start();
        var card = await rig.Card();
        var first = await rig.RunFor(card, 1);
        rig.Grant.Off("SND-LINEAR-002");

        var refused = await rig.Step(first, "In Review");

        Assert.Equal("SND-LINEAR-002", refused.Error.Code);
        Assert.Equal(0, rig.Sent);

        // Linear moves to Todo and Sindri syncs; the pre-read failure left no stale seenStateId so re-run succeeds cleanly
        rig.Grant.On();
        rig.ChangedInLinear(LinearStateRig.Todo);
        rig.Synced(LinearStateRig.Todo);
        var rerun = await rig.Step(await rig.Rerun(first, card, 2), "In Review");

        Assert.True(rerun.IsSuccess);
        Assert.Equal((LinearStateRig.Review, 1), (rig.InLinear, rig.Sent));
    }

    // why: Linear took the move, so the step is done (#5485): failing it would have the run send the move again
    [Fact]
    public async Task A_post_write_recording_failure_is_a_done_move_and_a_human_revert_is_not_overwritten()
    {
        var rig = await LinearStateRig.Start();
        var card = await rig.Card();
        var first = await rig.RunFor(card, 1);
        rig.FailRecording(SindriErrors.LeaseLost.With("lease lost"));

        var moved = await rig.Step(first, "In Review");

        Assert.True(moved.IsSuccess, moved.IsError ? moved.Error.ToString() : null);
        Assert.Equal((LinearStateRig.Review, 1), (rig.InLinear, rig.Sent));

        // A human reverts Linear back to In Progress and Sindri syncs; the re-run compares against target (Review), sees conflict, and does not overwrite
        rig.FailRecording(error: null);
        rig.ChangedInLinear(LinearStateRig.Progress);
        rig.Synced(LinearStateRig.Progress);
        var rerun = await rig.Step(await rig.Rerun(first, card, 2), "In Review");

        Assert.Equal(SindriErrors.GraphBlockFailed.Code, rerun.Error.Code);
        Assert.Contains("In Progress", rerun.Error.Message, StringComparison.Ordinal);
        Assert.Equal((LinearStateRig.Progress, 1), (rig.InLinear, rig.Sent));
    }

    [Fact]
    public async Task A_pr_merged_trigger_resolves_its_bound_card_by_primary_pr_and_still_honours_hands_off()
    {
        var rig = await LinearStateRig.Start();
        var card = await rig.Card();
        await rig.Cards.H.Record(EventTypes.BoardSettingsUpdated, new BoardSettingsUpdated(BoardCardsHarness.Work, AutoMove: true), "test.auto-move:1");
        _ = (await rig.Cards.H.Cards().Link(new Core.Boards.BoardCardLinking(card, Core.Events.BoardCardLinkKind.Pr, "jthorare/agentic-workflow#5526", Primary: true), TestContext.Current.CancellationToken)).Value;
        await rig.Cards.H.Boards.CatchUp();

        const string prMergedTrigger = """{"kind":"connection_event","event":"github.pr.merged","repo":"jthorare/agentic-workflow","number":5526}""";
        var run = await rig.Run(1, prMergedTrigger);
        var moved = await rig.Move(run, "Done");

        Assert.True(moved.IsSuccess, moved.IsError ? moved.Error.ToString() : null);
        Assert.Equal((LinearStateRig.Done, 1), (rig.InLinear, rig.Sent));

        _ = (await rig.HandsOff(card)).Value;
        var blocked = await rig.Move(await rig.Run(2, prMergedTrigger), "In Review");
        Assert.Equal(SindriErrors.CardHandsOff.Code, blocked.Error.Code);
        Assert.Equal(1, rig.Sent);
    }

    // board_settle archives the card right before the move, so the move must still find it (issue 5849)
    [Fact]
    public async Task A_pr_merged_trigger_moves_the_issue_of_a_card_that_was_just_archived()
    {
        var rig = await LinearStateRig.Start();
        var card = await rig.Card();
        await rig.Cards.H.Record(EventTypes.BoardSettingsUpdated, new BoardSettingsUpdated(BoardCardsHarness.Work, AutoMove: true), "test.auto-move:2");
        _ = (await rig.Cards.H.Cards().Link(new Core.Boards.BoardCardLinking(card, Core.Events.BoardCardLinkKind.Pr, "jthorare/agentic-workflow#5526", Primary: true), TestContext.Current.CancellationToken)).Value;
        _ = (await rig.Cards.H.Cards().Move(new Core.Boards.BoardCardMoving(card, "Done", Automated: true) { Archive = true }, TestContext.Current.CancellationToken)).Value;
        await rig.Cards.H.Boards.CatchUp();

        var run = await rig.Run(1, """{"kind":"connection_event","event":"github.pr.merged","repo":"jthorare/agentic-workflow","number":5526}""");
        var moved = await rig.Move(run, "Done");

        Assert.True(moved.IsSuccess, moved.IsError ? moved.Error.ToString() : null);
        Assert.Equal((LinearStateRig.Done, 1), (rig.InLinear, rig.Sent));
    }

    [Fact]
    public async Task A_pr_merged_trigger_moves_no_issue_when_auto_move_is_off()
    {
        var rig = await LinearStateRig.Start();
        var card = await rig.Card();
        _ = (await rig.Cards.H.Cards().Link(new Core.Boards.BoardCardLinking(card, Core.Events.BoardCardLinkKind.Pr, "jthorare/agentic-workflow#5526", Primary: true), TestContext.Current.CancellationToken)).Value;
        await rig.Cards.H.Boards.CatchUp();

        var run = await rig.Run(1, """{"kind":"connection_event","event":"github.pr.merged","repo":"jthorare/agentic-workflow","number":5526}""");
        var moved = await rig.Move(run, "Done");

        Assert.True(moved.IsSuccess, moved.IsError ? moved.Error.ToString() : null);
        Assert.False(moved.Value.Moved);
        Assert.Equal(0, rig.Sent);
    }

    [Fact]
    public async Task A_persons_rerun_of_a_merge_run_moves_the_issue_when_auto_move_is_off()
    {
        var rig = await LinearStateRig.Start();
        var card = await rig.Card();
        _ = (await rig.Cards.H.Cards().Link(new Core.Boards.BoardCardLinking(card, Core.Events.BoardCardLinkKind.Pr, "jthorare/agentic-workflow#5526", Primary: true), TestContext.Current.CancellationToken)).Value;
        await rig.Cards.H.Boards.CatchUp();
        const string merged = """{"kind":"connection_event","event":"github.pr.merged","repo":"jthorare/agentic-workflow","number":5526}""";
        var first = await rig.Run(1, merged);

        // why: the text is the constant just above.
        var trigger = JsonNode.Parse(merged)!.AsObject();
        trigger["kind"] = "rerun";
        trigger["of"] = first.Value;
        trigger["fromNode"] = "move";
        trigger["by"] = "human:cli";
        trigger["original"] = JsonNode.Parse(merged);
        var moved = await rig.Move(await rig.Run(2, trigger.ToJsonString()), "Done");

        Assert.True(moved.IsSuccess, moved.IsError ? moved.Error.ToString() : null);
        Assert.True(moved.Value.Moved);
        Assert.Equal((LinearStateRig.Done, 1), (rig.InLinear, rig.Sent));
    }
}
