using Aw.Sindri.Client;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Host;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Temporalio.Testing;

namespace Aw.Sindri.Tests.Graph.Blocks;

/// <summary>A workflow step that reads the board's views while they are behind the ledger waits and runs again; it fails only when the views have stopped (issue 5977).</summary>
[Lane(TestLane.Unit)]
public sealed class BlockViewsLagTests
{
    private static readonly BoardId _board = BoardId.From("brd-1");
    private static readonly BoardCardId _card = BoardCardId.From("crd-1");
    private static readonly WorkflowRunId _run = WorkflowRunId.From("lag-test@1:1");
    private static readonly TimeSpan _hang = TimeSpan.FromSeconds(10);

    private readonly ViewsHarness _h = new();
    private readonly SteppedClock _clock;
    private readonly ProjectorProgress _progress;
    private readonly InMemoryWorkflowRunStore _runs;

    public BlockViewsLagTests()
    {
        _clock = new SteppedClock(_h.Slice.Clock);
        _progress = new ProjectorProgress(_clock);
        _runs = new InMemoryWorkflowRunStore(_clock);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false, null)]
    [InlineData(true, null)]
    [InlineData(false, "SND-VIEW-001: database is locked")]
    public async Task A_step_waits_for_views_that_catch_up_after_a_while(bool rebuilding, string? failedPass)
    {
        await RecordThreeAndFoldTwo();
        _progress.Publish(new ViewsStatus(2, 3, ProjectedAt: null, rebuilding, Stalled: failedPass is not null, StalledAt: null, failedPass));

        var running = Run(CardBlock());
        for (var second = 0; second < 30; second++)
        {
            await _clock.Step(TimeSpan.FromSeconds(1), () => running.IsCompleted);
            Assert.False(running.IsCompleted, "the step gave up while the views were catching up");
        }

        await CatchUp();
        await _clock.Step(TimeSpan.FromSeconds(1), () => running.IsCompleted);
        var outcome = await running.WaitAsync(_hang, TimeProvider.System, Token);

        Assert.Null(outcome.Error);
        Assert.Equal(NodeRunStatus.Succeeded, outcome.Status);
        Assert.True(JsonNode.Parse(outcome.Output!)!["handsOff"]!.GetValue<bool>());   // why: Succeeded stores an output; the third event is in it
    }

    [Fact]
    public async Task Views_that_never_catch_up_fail_the_step_after_5_minutes_and_say_they_stalled()
    {
        await RecordThreeAndFoldTwo();
        _progress.Publish(At(2));
        var began = _clock.GetUtcNow();

        var running = Run(CardBlock());
        for (var seconds = 0; seconds < 400 && !running.IsCompleted; seconds += 10)
        {
            await _clock.Step(TimeSpan.FromSeconds(10), () => running.IsCompleted);
        }

        var outcome = await running.WaitAsync(_hang, TimeProvider.System, Token);

        Assert.Equal(NodeRunStatus.Failed, outcome.Status);
        Assert.Equal("SND-VIEW-001: views stalled: still at 2 after 5 minutes, waiting for 3; the step didn't finish (fix: sindri views rebuild)", outcome.Error);
        Assert.InRange(_clock.GetUtcNow() - began, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(6));
    }

    [Fact]
    public async Task Views_stopped_on_an_event_fail_the_step_at_once()
    {
        await RecordThreeAndFoldTwo();
        _progress.Publish(At(2) with { Stalled = true, StalledAt = 3, StalledType = EventTypes.BoardCardFlagsSet });

        var outcome = await Run(CardBlock()).WaitAsync(_hang, TimeProvider.System, Token);

        Assert.Equal(NodeRunStatus.Failed, outcome.Status);
        Assert.Equal($"SND-VIEW-001: views stalled at 3 ({EventTypes.BoardCardFlagsSet}); the step didn't finish (fix: sindri views rebuild)", outcome.Error);
    }

    [Fact]
    public async Task A_write_step_refused_for_lag_runs_again_and_writes_once()
    {
        await RecordThreeAndFoldTwo();
        await CatchUp();
        var port = new RefusingSettlePort(SindriErrors.ViewsBehind.With("views at cursor 2, waiting for 3"));

        var running = Run(new BoardSettleBlock(port));
        await _clock.Step(TimeSpan.FromSeconds(1), () => running.IsCompleted);
        var outcome = await running.WaitAsync(_hang, TimeProvider.System, Token);

        Assert.Null(outcome.Error);
        Assert.Equal(NodeRunStatus.Succeeded, outcome.Status);
        Assert.Equal((2, 1), (port.Calls, port.Writes));
    }

    [Fact]
    public async Task A_step_that_failed_for_another_reason_is_not_run_again()
    {
        await RecordThreeAndFoldTwo();
        await CatchUp();
        var port = new RefusingSettlePort(SindriErrors.GraphBlockFailed.With("no stored record says the PR merged"));

        var outcome = await Run(new BoardSettleBlock(port)).WaitAsync(_hang, TimeProvider.System, Token);

        Assert.Equal(NodeRunStatus.Failed, outcome.Status);
        Assert.Equal((1, 0), (port.Calls, port.Writes));
    }

    [Fact]
    public async Task A_run_that_was_cancelled_during_the_wait_does_not_run_the_step_again()
    {
        await RecordThreeAndFoldTwo();
        await CatchUp();
        var port = new RefusingSettlePort(SindriErrors.ViewsBehind.With("views at cursor 2, waiting for 3"));

        var running = Run(new BoardSettleBlock(port));
        await _clock.Armed(() => running.IsCompleted);
        _ = (await _runs.SetStatus(_run, WorkflowRunStatus.Cancelled, outputs: null, error: null, Token)).Value;
        await _clock.Step(TimeSpan.FromSeconds(1), () => running.IsCompleted);
        var outcome = await running.WaitAsync(_hang, TimeProvider.System, Token);

        Assert.Equal((1, 0), (port.Calls, port.Writes));
        Assert.StartsWith("SND-GRAPH-107: ", outcome.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_views_error_after_Linear_took_the_write_is_not_lag()
    {
        await RecordThreeAndFoldTwo();
        _progress.Publish(At(2) with { Stalled = true, StalledType = "SND-VIEW-001: database is locked" });
        using var applied = JsonDocument.Parse("\"applied\"");
        var port = new AppliedLinearPort(SindriErrors.ViewsStalled.With("views.db: database is locked").WithExtension("outcome", applied.RootElement));

        var outcome = await Run(new LinearMoveStateBlock(port)).WaitAsync(_hang, TimeProvider.System, Token);

        Assert.Equal(NodeRunStatus.Failed, outcome.Status);
        Assert.Equal("SND-VIEW-001: views.db: database is locked", outcome.Error);
        Assert.Equal(1, port.Calls);
    }

    [Fact]
    public async Task The_host_gives_the_engine_the_wait()
    {
        await using var provider = Composition.Compose(new ServiceCollection(), static _ => null, new FakeTimeProvider()).BuildServiceProvider();

        Assert.NotNull(provider.GetService<ViewsCatchUp>());   // why: GraphBlockActivities takes it when it is registered and runs without it when it isn't
    }

    private static ViewsStatus At(long cursor) => new(cursor, 3, ProjectedAt: null, Rebuilding: false, Stalled: false, StalledAt: null, StalledType: null);

    private BoardCardBlock CardBlock() => new(_h.Views, _h.Slice.Store, _progress);

    // the board, the card and a pause are recorded; the views hold the first two
    private async Task RecordThreeAndFoldTwo()
    {
        var slice = _h.Slice;
        var lease = await slice.HoldLease();
        _ = (await slice.Store.Append(slice.Events.Entry(EventTypes.BoardCreated, new BoardCreated(_board, "Work", ["Todo"], Repo: null), "board"), lease, Token)).Value;
        _ = (await slice.Store.Append(slice.Events.Entry(EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, "Todo", "Task", IssueKey: null, PrimaryPr: null), "card"), lease, Token)).Value;
        _ = (await slice.Store.Append(slice.Events.Entry(EventTypes.BoardCardFlagsSet, new BoardCardFlagsSet(_card, HandsOff: true, Version: 2), "pause"), lease, Token)).Value;
        await _h.Apply((await slice.Store.ReadAfter(0, 2, Token)).Value);
    }

    private async Task CatchUp()
    {
        await _h.Apply((await _h.Slice.Store.ReadAfter(2, 1, Token)).Value);
        _progress.Publish(At(3));
    }

    // the engine's own activity over one node, as a run calls it
    private async Task<GraphBlockOutcome> Run(IGraphBlock block)
    {
        var workflows = new InMemoryWorkflowStore(_clock);
        var workflow = WorkflowId.From("WF-00000000000000000000000000005977");
        var node = new GraphNode(NodeId.From("step"), block.Type, Title: null, new JsonObject { ["cardId"] = _card.Value, ["state"] = "In Review" });
        var spec = new GraphSpec(Version: 1, "Lag test", Description: null, "unlimited", Resources: null, [node], []);
        _ = (await workflows.Create(workflow, WorkflowSlug.From("lag-test"), spec, "owner", Token)).Value;
        var run = new WorkflowRun(_run, workflow, Revision: 1, """{"kind":"manual"}""", WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, _clock.GetUtcNow(), EndedAt: null);
        _ = (await _runs.Insert(run, Token)).Value;
        var activities = new GraphBlockActivities(new GraphBlockRegistry([block]), _runs, workflows, views: new ViewsCatchUp(_progress, _h.Slice.Store, _clock));
        return await new ActivityEnvironment().RunAsync(() => activities.RunBlockAsync(_run, node.Id, itemIndex: 0));
    }

    /// <summary>Answers <paramref name="first"/> to the first call and writes nothing; every later call settles the card.</summary>
    private sealed class RefusingSettlePort(Error first) : IBoardSettlePort
    {
        public int Calls { get; private set; }

        public int Writes { get; private set; }

        public ValueTask<Result<BoardSettled>> Settle(WorkflowRunId run, BoardCardId card, CancellationToken cancellationToken)
        {
            if (++Calls == 1)
            {
                return ValueTask.FromResult<Result<BoardSettled>>(first);
            }

            Writes++;
            return ValueTask.FromResult<Result<BoardSettled>>(new BoardSettled(card, "Done", [], Changed: true));
        }

        public ValueTask<Result<BoardSettled?>> SettleByPr(WorkflowRunId run, string pr, CancellationToken cancellationToken) =>
            throw new NotSupportedException("these tests settle by card id");
    }

    /// <summary>Linear takes every move, then the re-read after it fails with <paramref name="reread"/>.</summary>
    private sealed class AppliedLinearPort(Error reread) : ILinearStatePort
    {
        public int Calls { get; private set; }

        public ValueTask<Result<LinearStateMoved>> Move(LinearStateMove move, CancellationToken cancellationToken)
        {
            Calls++;
            return ValueTask.FromResult<Result<LinearStateMoved>>(reread);
        }
    }
}
