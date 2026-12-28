using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>A 'run_workflow' wait of several passes on the time-skipping server (issue 6979).</summary>
[Lane(TestLane.Integration)]
public sealed class LongRunWorkflowWaitTests
{
    private static readonly GraphCallEnd _open = new(GraphCallEnd.StillRunning, Outputs: null, Error: null);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<WorkflowSlug> Callee(GraphRig rig) =>
        WorkflowSlug.From(await rig.DefineCallee(GraphRig.Spec("unlimited", [GraphRig.Node("start", "workflow_call"), GraphRig.Node("a", "echo")], [GraphRig.Edge("start", "a")])));

    private static GraphNode Call(WorkflowSlug callee) =>
        GraphRig.Node("call", "run_workflow", config: new JsonObject { ["workflow"] = callee.Value, ["wait"] = true, ["waitSeconds"] = 1800 });

    private static async Task<IReadOnlyList<WorkflowRun>> Callees(GraphRig rig) =>
        (await rig.Runs.Recent(WorkflowId.From("WF-00000000000000000000000000000002"), 0, 50, Token)).Value;

    [Fact]
    public async Task A_wait_of_three_passes_ends_with_the_called_runs_result_and_starts_it_once()
    {
        await using var rig = await GraphRig.StartAsync();
        var callee = await Callee(rig);
        var workflow = await rig.Define(GraphRig.Spec("unlimited", [GraphRig.Node("start", "manual"), Call(callee)], [GraphRig.Edge("start", "call")]));
        rig.Calls.Waiting = static (number, _) => Task.FromResult(number < 3 ? _open : null);

        var started = await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.Unlimited, """{"kind":"manual"}""");
        var run = await rig.Final(started.RunId, TimeSpan.FromMinutes(2));

        Assert.Equal(WorkflowRunStatus.Succeeded, run.Status);
        Assert.Equal(3, rig.Calls.Waits);
        _ = Assert.Single(await Callees(rig));
    }

    [Fact]
    public async Task A_wait_whose_passes_are_over_fails_the_run_and_leaves_the_called_run_alone()
    {
        await using var rig = await GraphRig.StartAsync();
        var callee = await Callee(rig);
        var workflow = await rig.Define(GraphRig.Spec("unlimited", [GraphRig.Node("start", "manual"), Call(callee)], [GraphRig.Edge("start", "call")]));
        rig.Calls.Waiting = static (_, _) => Task.FromResult<GraphCallEnd?>(_open);

        var started = await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.Unlimited, """{"kind":"manual"}""");
        var run = await rig.Final(started.RunId, TimeSpan.FromMinutes(2));

        Assert.Equal(WorkflowRunStatus.Failed, run.Status);
        Assert.Contains("did not end within 1800 seconds", run.Error, StringComparison.Ordinal);
        Assert.Equal(3, rig.Calls.Waits);
    }

    [Fact]
    public async Task A_cancel_of_the_calling_run_ends_a_wait_in_its_second_pass()
    {
        await using var rig = await GraphRig.StartAsync();
        var callee = await Callee(rig);
        var workflow = await rig.Define(GraphRig.Spec("unlimited", [GraphRig.Node("start", "manual"), Call(callee)], [GraphRig.Edge("start", "call")]));
        var second = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Calls.Waiting = async (number, cancel) =>
        {
            if (number > 1)
            {
                _ = second.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, cancel);
            }

            return _open;
        };
        var started = await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.Unlimited, """{"kind":"manual"}""");
        await second.Task.WaitAsync(TimeSpan.FromMinutes(1), Token);

        var run = await rig.Cancel(started.RunId, whenParked: false);

        Assert.Equal(WorkflowRunStatus.Cancelled, run.Status);
        Assert.Equal(2, rig.Calls.Waits);
    }

    [Fact]
    public async Task A_wait_of_two_passes_inside_for_each_starts_one_called_run_per_item()
    {
        await using var rig = await GraphRig.StartAsync();
        var callee = await Callee(rig);
        var workflow = await rig.Define(GraphRig.Spec("unlimited",
            [
                GraphRig.Node("start", "manual"),
                GraphRig.Node("each", "for_each", config: new JsonObject { ["items"] = "{{trigger.items}}" }),
                Call(callee),
                GraphRig.Node("gather", "collect", config: new JsonObject { ["value"] = "{{item}}" }),
            ],
            [GraphRig.Edge("start", "each"), GraphRig.Edge("each", "call"), GraphRig.Edge("call", "gather")]));
        rig.Calls.Waiting = static (number, _) => Task.FromResult(number % 2 == 1 ? _open : null);

        var started = await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.Unlimited, """{"kind":"manual","items":["a","b"]}""");
        var run = await rig.Final(started.RunId, TimeSpan.FromMinutes(2));

        Assert.Equal(WorkflowRunStatus.Succeeded, run.Status);
        Assert.Equal(4, rig.Calls.Waits);
        Assert.Equal(2, (await Callees(rig)).Count);
    }

    [Fact]
    public async Task Two_waits_in_one_run_end_with_their_results_after_a_restart_of_the_worker_during_a_pass()
    {
        // why: no cache: the time-skipping server never moves a workflow task off a stopped worker's sticky queue
        await using var rig = await GraphRig.StartAsync(agents: null!, static o => o.MaxCachedWorkflows = 0);
        var callee = await Callee(rig);
        var workflow = await rig.Define(GraphRig.Spec("unlimited",
            [GraphRig.Node("start", "manual"), Call(callee), GraphRig.Node("next", "run_workflow", config: Call(callee).Config.DeepClone().AsObject())],
            [GraphRig.Edge("start", "call"), GraphRig.Edge("call", "next")]));
        var second = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Calls.Waiting = async (number, cancel) =>
        {
            if (number == 2)
            {
                _ = second.TrySetResult();
                await Task.Delay(TimeSpan.FromSeconds(2), TimeProvider.System, cancel);
            }

            return number % 2 == 1 ? _open : null;
        };
        var started = await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.Unlimited, """{"kind":"manual"}""");
        await second.Task.WaitAsync(TimeSpan.FromMinutes(1), Token);

        await rig.RestartWorker();
        var run = await rig.Final(started.RunId, TimeSpan.FromMinutes(2));

        Assert.Equal(WorkflowRunStatus.Succeeded, run.Status);
        Assert.Equal("succeeded", (await rig.NodeOutput(run.Id, "call"))!["status"]!.GetValue<string>());
        Assert.Equal("succeeded", (await rig.NodeOutput(run.Id, "next"))!["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_restart_after_the_called_run_started_and_before_its_id_is_known_takes_up_that_run()
    {
        // why: no cache: the time-skipping server leaves the next task on the stopped worker's queue
        await using var rig = await GraphRig.StartAsync(agents: null!, static o => o.MaxCachedWorkflows = 0);
        var callee = await Callee(rig);
        var workflow = await rig.Define(GraphRig.Spec("unlimited", [GraphRig.Node("start", "manual"), Call(callee)], [GraphRig.Edge("start", "call")]));
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var starts = 0;
        rig.Calls.Started = async cancel =>
        {
            if (Interlocked.Increment(ref starts) == 1)
            {
                _ = held.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, cancel);
            }
        };
        var started = await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.Unlimited, """{"kind":"manual"}""");
        await held.Task.WaitAsync(TimeSpan.FromMinutes(1), Token);

        await rig.RestartWorker();
        var run = await rig.Final(started.RunId, TimeSpan.FromMinutes(1));

        Assert.Equal(WorkflowRunStatus.Succeeded, run.Status);
        Assert.Equal(2, starts);
        var called = Assert.Single(await Callees(rig));
        Assert.Equal(called.Id.Value, (await rig.NodeOutput(run.Id, "call"))!["runId"]!.GetValue<string>());
    }

    [Fact]
    public async Task Six_restarts_in_a_row_do_not_end_a_wait_of_one_pass()
    {
        const int Restarts = 6;
        // why: no cache: the time-skipping server leaves the next task on the stopped worker's queue
        await using var rig = await GraphRig.StartAsync(agents: null!, static o => o.MaxCachedWorkflows = 0);
        var callee = await Callee(rig);
        var call = GraphRig.Node("call", "run_workflow", config: new JsonObject { ["workflow"] = callee.Value, ["wait"] = true, ["waitSeconds"] = 600 });
        var workflow = await rig.Define(GraphRig.Spec("unlimited", [GraphRig.Node("start", "manual"), call], [GraphRig.Edge("start", "call")]));
        var held = new SemaphoreSlim(0);
        rig.Calls.Waiting = async (number, cancel) =>
        {
            if (number <= Restarts)
            {
                _ = held.Release();
                await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, cancel);
            }

            return null;
        };
        var started = await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.Unlimited, """{"kind":"manual"}""");
        for (var restart = 0; restart < Restarts; restart++)
        {
            Assert.True(await held.WaitAsync(TimeSpan.FromMinutes(1), Token));
            await rig.RestartWorker();
        }

        var run = await rig.Final(started.RunId, TimeSpan.FromMinutes(1));

        Assert.Equal(WorkflowRunStatus.Succeeded, run.Status);
        Assert.Equal(Restarts + 1, rig.Calls.Waits);
        _ = Assert.Single(await Callees(rig));
    }
}
