using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Testing.Workflow;
using Microsoft.Extensions.Time.Testing;
using Temporalio.Testing;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>
/// <see cref="ActivityHeartbeat"/> inside <see cref="GraphBlockActivities.RunBlockAsync"/> heartbeats Temporal every 15 s while a
/// long-running block such as 'meta_gate_run' executes, stops heartbeating when the block returns, and propagates activity cancellation
/// as <see cref="OperationCanceledException"/> rather than turning it into a node failure.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class GraphBlockActivityHeartbeatTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Long_running_meta_gate_run_heartbeats_every_15s_and_stops_when_finished()
    {
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource<Result<MetaGateVerdict>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (activities, runId, nodeId) = await Setup(clock, new ScriptedGatePort((ask, ct) =>
        {
            _ = started.TrySetResult();
            return new ValueTask<Result<MetaGateVerdict>>(finish.Task);
        }));

        var beats = 0;
        var beatReached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var env = new ActivityEnvironment
        {
            Heartbeater = details =>
            {
                if (Interlocked.Increment(ref beats) >= 2)
                {
                    _ = beatReached.TrySetResult();
                }
            },
        };

        var running = env.RunAsync(() => activities.RunBlockAsync(runId, nodeId, itemIndex: 0));
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, Token);

        clock.Advance(TimeSpan.FromSeconds(15));
        clock.Advance(TimeSpan.FromSeconds(15));
        await beatReached.Task.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, Token);
        Assert.True(Volatile.Read(ref beats) >= 2);

        _ = finish.TrySetResult(new MetaGateVerdict(MetaGateOutcome.Passed, "demo-team", "gate run 1 of #42: PASS", []));
        var outcome = await running.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, Token);

        Assert.Equal(NodeRunStatus.Succeeded, outcome.Status);
        var countAtEnd = Volatile.Read(ref beats);
        clock.Advance(TimeSpan.FromSeconds(60));
        await Task.Delay(TimeSpan.FromMilliseconds(30), TimeProvider.System, Token);
        Assert.Equal(countAtEnd, Volatile.Read(ref beats));
    }

    [Fact]
    public async Task Cancelling_the_activity_delivers_cancellation_to_meta_gate_run_and_propagates_OperationCanceledException()
    {
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var portCancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (activities, runId, nodeId) = await Setup(clock, new ScriptedGatePort(async (ask, ct) =>
        {
            _ = started.TrySetResult();
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                _ = portCancelled.TrySetResult();
                throw;
            }

            return new MetaGateVerdict(MetaGateOutcome.Passed, ask.Team ?? "demo-team", "unreachable", []);
        }));

        ActivityEnvironment? env = null;
        env = new ActivityEnvironment { Heartbeater = details => env!.Cancel() };

        var running = env.RunAsync(() => activities.RunBlockAsync(runId, nodeId, itemIndex: 0));
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, Token);

        clock.Advance(TimeSpan.FromSeconds(15));

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await running.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, Token));
        await portCancelled.Task.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, Token);
    }

    private static async Task<(GraphBlockActivities Activities, WorkflowRunId RunId, NodeId NodeId)> Setup(FakeTimeProvider clock, IMetaGatePort port)
    {
        var runs = new InMemoryWorkflowRunStore(clock);
        var workflows = new InMemoryWorkflowStore(clock);
        var workflow = WorkflowId.From("WF-00000000000000000000000000000052");
        var node = new GraphNode(NodeId.From("gate"), "meta_gate_run", Title: null, new JsonObject { ["repo"] = "web", ["pr"] = 42, ["action"] = "gate" });
        var spec = new GraphSpec(Version: 1, "Heartbeat test", Description: null, "unlimited", Resources: null, [node], []);
        _ = (await workflows.Create(workflow, WorkflowSlug.From("hb-test"), spec, "owner", Token)).Value;
        var run = new WorkflowRun(WorkflowRunId.From("hb-test@1:1"), workflow, Revision: 1, """{"kind":"manual"}""", WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, clock.GetUtcNow(), EndedAt: null);
        _ = (await runs.Insert(run, Token)).Value;
        var activities = new GraphBlockActivities(new GraphBlockRegistry([new MetaGateRunBlock(port)]), runs, workflows, clock: clock);
        return (activities, run.Id, node.Id);
    }

    private sealed class ScriptedGatePort(Func<MetaGateAsk, CancellationToken, ValueTask<Result<MetaGateVerdict>>> run) : IMetaGatePort
    {
        public ValueTask<Result<MetaGateVerdict>> Run(MetaGateAsk ask, CancellationToken cancellationToken) => run(ask, cancellationToken);
    }
}
