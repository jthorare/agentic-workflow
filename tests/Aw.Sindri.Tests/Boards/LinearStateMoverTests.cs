using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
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
}
