using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Lease;
using Temporalio.Worker;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>Issue 7057: Sindri can save nothing for a while because the computer is very busy. A run that was going on lives through it.</summary>
[Lane(TestLane.Integration)]
public sealed class GraphPauseTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_run_waits_out_a_long_pause_of_the_writes_and_then_goes_on()
    {
        await using var rig = await GraphRig.StartAsync();
        var workflow = await rig.Define(GraphRig.Spec("queue",
            [GraphRig.Node("start", "manual"), GraphRig.Node("busy", "hold"), GraphRig.Node("after", "echo")],
            [GraphRig.Edge("start", "busy"), GraphRig.Edge("busy", "after")]));
        var started = await rig.Trigger(workflow, 1, GraphConcurrency.Queue);
        await rig.Blocks.Entered.WaitAsync(TimeSpan.FromSeconds(30), TimeProvider.System, Token);
        var old = rig.Held.Current ?? throw new InvalidOperationException("the rig holds a lease");

        Assert.True(rig.Held.PauseWrites(old, KnownInstants.Epoch));
        rig.Blocks.Release();
        // why: ten refused attempts take 51 s of waits, which the server skips; while an attempt itself waits, the server holds its clock and the skip ends only after the pause
        var skip = rig.Environment.DelayAsync(TimeSpan.FromMinutes(5));
        var inPause = await StatusAfter(rig, started.RunId, TimeSpan.FromSeconds(8));
        var next = (await rig.Reclaim(old, Token)).Value;
        _ = rig.Held.ResumeWrites(next, KnownInstants.Epoch.AddMinutes(5));
        var run = await rig.Final(started.RunId);

        Assert.Equal(WorkflowRunStatus.Running, inPause);
        Assert.True(run.Status == WorkflowRunStatus.Succeeded, run.Error);
        Assert.Equal(NodeRunStatus.Succeeded, (await rig.NodeStatuses(started.RunId))["after"]);
        await skip.WaitAsync(TimeSpan.FromSeconds(30), TimeProvider.System, Token);
    }

    [Fact]
    public async Task A_stop_ends_a_waiting_record_at_once_and_the_run_goes_on_after_the_next_start()
    {
        var arrivals = new ActivityArrivals();
        await using var rig = await RestartableRig(arrivals);
        var started = await Busy(rig);
        var old = Pause(rig);
        var waits = arrivals.Next("GraphRecordNode", static () => { });
        rig.Blocks.Release();
        await waits.WaitAsync(TimeSpan.FromSeconds(30), TimeProvider.System, Token);

        var stopped = await StopsInPause(rig, old);
        Assert.True(stopped, "the worker had not stopped after 5 seconds");
        var run = await rig.Final(started);

        Assert.True(run.Status == WorkflowRunStatus.Succeeded, run.Error);
        await EachNodeIsRecordedOnce(rig, started);
    }

    [Fact]
    public async Task A_step_that_a_stop_met_before_it_started_runs_once_after_the_next_start()
    {
        var arrivals = new ActivityArrivals();
        await using var rig = await RestartableRig(arrivals);
        var started = await Busy(rig);
        LeaseGrant? old = null;
        var waits = arrivals.Next("GraphRunBlock", () => old = Pause(rig));
        rig.Blocks.Release();
        await waits.WaitAsync(TimeSpan.FromSeconds(30), TimeProvider.System, Token);

        var stopped = await StopsInPause(rig, old!);
        Assert.True(stopped, "the worker had not stopped after 5 seconds");
        await AfterRanOnce(rig, started);
    }

    [Fact]
    public async Task A_waiting_step_that_the_worker_cancels_before_it_says_that_it_stops_runs_once_after_the_next_start()
    {
        var arrivals = new ActivityArrivals();
        Task? late = null;
        await using var rig = await RestartableRig(arrivals, options => late = arrivals.TellOfStopLate(options));
        var started = await Busy(rig);
        LeaseGrant? old = null;
        var waits = arrivals.Next("GraphRunBlock", () => old = Pause(rig));
        rig.Blocks.Release();
        await waits.WaitAsync(TimeSpan.FromSeconds(30), TimeProvider.System, Token);

        Assert.True(await StopsInPause(rig, old!), "the worker had not stopped after 5 seconds");
        Assert.True(late!.IsCompletedSuccessfully, "the stop did not meet the late notice");
        await AfterRanOnce(rig, started);
    }

    [Fact]
    public async Task A_step_that_got_no_thread_before_the_stop_runs_once_after_the_next_start()
    {
        var arrivals = new ActivityArrivals();
        await using var rig = await RestartableRig(arrivals);
        var started = await Busy(rig);
        var arrived = arrivals.HoldNext("GraphRunBlock");
        rig.Blocks.Release();
        await arrived.WaitAsync(TimeSpan.FromSeconds(30), TimeProvider.System, Token);

        await rig.RestartWorker();

        await AfterRanOnce(rig, started);
    }

    [Fact]
    public async Task A_record_that_a_pause_and_a_stop_met_halfway_is_whole_after_the_next_start()
    {
        var arrivals = new ActivityArrivals();
        await using var rig = await RestartableRig(arrivals);
        var started = await Busy(rig);
        var halfway = new TaskCompletionSource<LeaseGrant>(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.RunFaults.FailWhen = c =>
        {
            if (c.Op == RunOp.RecordNodeRun && !halfway.Task.IsCompleted)
            {
                _ = halfway.TrySetResult(Pause(rig));   // the node's row is written after this, its event is refused
            }

            return false;
        };
        rig.Blocks.Release();
        var old = await halfway.Task.WaitAsync(TimeSpan.FromSeconds(30), TimeProvider.System, Token);

        Assert.True(await StopsInPause(rig, old), "the worker had not stopped after 5 seconds");
        var run = await rig.Final(started);

        Assert.True(run.Status == WorkflowRunStatus.Succeeded, run.Error);
        await EachNodeIsRecordedOnce(rig, started);
    }

    [Fact]
    public async Task A_stop_in_the_last_attempt_of_a_record_does_not_lose_it()
    {
        const int Attempts = 10;
        var arrivals = new ActivityArrivals();
        await using var rig = await RestartableRig(arrivals);
        var started = await Busy(rig);
        var refused = 0;
        LeaseGrant? old = null;
        var last = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.RunFaults.FailWhen = c =>
        {
            if (c.Op != RunOp.RecordNodeRun || refused == Attempts - 1)
            {
                return false;
            }

            if (++refused == Attempts - 1)
            {
                last.SetResult(arrivals.Next("GraphRecordNode", () => old = Pause(rig)));
            }

            return true;
        };
        rig.Blocks.Release();
        // why: the waits between the attempts take about 51 s, which the server skips; it holds its clock while the last attempt waits, so the skip ends only after the pause
        var skip = rig.Environment.DelayAsync(TimeSpan.FromMinutes(2));
        await (await last.Task.WaitAsync(TimeSpan.FromSeconds(30), TimeProvider.System, Token)).WaitAsync(TimeSpan.FromSeconds(30), TimeProvider.System, Token);

        Assert.True(await StopsInPause(rig, old!), "the worker had not stopped after 5 seconds");
        var run = await rig.Final(started);

        Assert.True(run.Status == WorkflowRunStatus.Succeeded, run.Error);
        await skip;
        await EachNodeIsRecordedOnce(rig, started);
    }

    /// <summary>Starts a run of three nodes and waits until the one in the middle holds.</summary>
    private static async Task<WorkflowRunId> Busy(GraphRig rig)
    {
        var workflow = await rig.Define(GraphRig.Spec("queue",
            [GraphRig.Node("start", "manual"), GraphRig.Node("busy", "hold"), GraphRig.Node("after", "echo")],
            [GraphRig.Edge("start", "busy"), GraphRig.Edge("busy", "after")]));
        var started = await rig.Trigger(workflow, 1, GraphConcurrency.Queue);
        await rig.Blocks.Entered.WaitAsync(TimeSpan.FromSeconds(30), TimeProvider.System, Token);
        return started.RunId;
    }

    private static async Task AfterRanOnce(GraphRig rig, WorkflowRunId started)
    {
        var run = await rig.Final(started);
        Assert.True(run.Status == WorkflowRunStatus.Succeeded, run.Error);
        await EachNodeIsRecordedOnce(rig, started);
        _ = Assert.Single(rig.Blocks.Log, line => line.EndsWith("/after", StringComparison.Ordinal));
    }

    private static async Task EachNodeIsRecordedOnce(GraphRig rig, WorkflowRunId run)
    {
        _ = await rig.RowsWith($"workflow.run.finished workflow.run.finished:{run.Value}");
        var nodes = (await rig.Rows()).Where(static r => r.StartsWith("workflow.node.", StringComparison.Ordinal)).Select(static r => r.Split(' ')[1]);
        string[] ids = ["start", "busy", "after"];
        Assert.Equal(ids.SelectMany(n => new[] { $"workflow.node.started:{run.Value}:{n}:0", $"workflow.node.finished:{run.Value}:{n}:0" }), nodes, StringComparer.Ordinal);
    }

    // why: no cache: the time-skipping server never moves a workflow task off a stopped worker's sticky queue
    private static Task<GraphRig> RestartableRig(ActivityArrivals arrivals, Action<TemporalWorkerOptions>? more = null) => GraphRig.StartAsync(agents: null!, options =>
    {
        options.MaxCachedWorkflows = 0;
        arrivals.Watch(options);
        more?.Invoke(options);
    });

    private static LeaseGrant Pause(GraphRig rig)
    {
        var old = rig.Held.Current ?? throw new InvalidOperationException("the rig holds a lease");
        Assert.True(rig.Held.PauseWrites(old, KnownInstants.Epoch));
        return old;
    }

    /// <summary>Restarts the worker in the pause and then opens the writes; true when the old worker stopped while they were still paused.</summary>
    private static async Task<bool> StopsInPause(GraphRig rig, LeaseGrant old)
    {
        var restart = rig.RestartWorker();
        var stopped = await Task.WhenAny(restart, Task.Delay(TimeSpan.FromSeconds(5), TimeProvider.System, Token)) == restart;
        Assert.Null(rig.Held.Current);
        var next = (await rig.Reclaim(old, Token)).Value;
        Assert.Equal(old.Epoch + 1, next.Epoch);   // nobody took the lease between the pause and here, the stop neither
        _ = rig.Held.ResumeWrites(next, KnownInstants.Epoch.AddMinutes(5));
        await restart;
        return stopped;
    }

    /// <summary>The run's status once it ended, or after <paramref name="patience"/> of real time.</summary>
    private static async Task<WorkflowRunStatus> StatusAfter(GraphRig rig, WorkflowRunId run, TimeSpan patience)
    {
        var since = TimeProvider.System.GetTimestamp();
        while (true)
        {
            var status = (await rig.Runs.Get(run, Token)).Value.Status;
            if (status != WorkflowRunStatus.Running || TimeProvider.System.GetElapsedTime(since) > patience)
            {
                return status;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), TimeProvider.System, Token);
        }
    }
}
