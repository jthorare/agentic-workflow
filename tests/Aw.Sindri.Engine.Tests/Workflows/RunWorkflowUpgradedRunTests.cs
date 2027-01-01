using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Infrastructure.Workflows.Scheduling;
using Temporalio.Activities;
using Temporalio.Client;
using Temporalio.Exceptions;
using Temporalio.Worker;
using Temporalio.Workflows;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>
/// A run that began before the passes, had a wait cut then, and goes on after an update (issue 6979). A workflow of the test's own runs first as the earlier
/// build did, then a new worker replays it with the calls of this build: a later wait must still end as the called run ended.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class RunWorkflowUpgradedRunTests
{
    private const string Queue = "upgraded-run";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false, "second", 0)]
    [InlineData(true, "second", 0)]
    [InlineData(true, "first", 1)]
    public async Task A_later_wait_of_a_run_with_an_old_cut_wait_goes_on_until_it_has_the_answer(bool cutAgain, string laterNode, int laterItem)
    {
        var answer = await Upgraded(new Later(cutAgain, laterNode, laterItem));

        Assert.Equal("""old: failed; later: {"status":"succeeded"}""", answer);
    }

    [Fact]
    public async Task A_command_gate_cut_after_the_update_leaves_by_failed_in_a_run_with_an_old_cut_step()
    {
        var answer = await Upgraded(new Later(CutAgain: true, "gate", 0, Type: "command_gate"));

        Assert.StartsWith("old: failed; later: {", answer, StringComparison.Ordinal);
        Assert.Contains("\"interrupted\":true", answer, StringComparison.Ordinal);
    }

    private static async Task<string> Upgraded(Later later)
    {
        var server = new SindriTimeSkippingServer();
        await server.InitializeAsync();
        await using var disposed = server.ConfigureAwait(true);
        var client = server.Environment.Client;
        var passes = new HangingPass();

        WorkflowHandle<UpgradedRun, string> run;
        using (var before = new TemporalWorker(client, new TemporalWorkerOptions(Queue) { MaxCachedWorkflows = 0 }.AddWorkflow<RunBeforeTheUpdate>().AddAllActivities(passes)))
        {
            run = await before.ExecuteAsync(
                async () =>
                {
                    var started = await client.StartWorkflowAsync((UpgradedRun w) => w.Run(), new WorkflowOptions(Queue, Queue));
                    await passes.Cut.WaitAsync(TimeSpan.FromMinutes(1), Token);
                    while (!await started.QueryAsync(w => w.Parked))
                    {
                        await Task.Delay(TimeSpan.FromMilliseconds(100), TimeProvider.System, Token);
                    }

                    passes.Release();
                    return started;
                },
                Token);
        }

        using var after = new TemporalWorker(client, new TemporalWorkerOptions(Queue) { MaxCachedWorkflows = 0 }.AddWorkflow<UpgradedRun>().AddAllActivities(new HangingPass()));
        return await after.ExecuteAsync(
            async () =>
            {
                await run.SignalAsync(w => w.GoOn(later));
                return await run.GetResultAsync();
            },
            Token);
    }

    /// <summary>The wait after the update: whether it is cut too, and which node and loop item it is.</summary>
    private sealed record Later(bool CutAgain, string Node, int Item, string Type = "run_workflow");

    private sealed class HangingPass
    {
        private readonly TaskCompletionSource _cut = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Cut => _cut.Task;

        public void Release() => _ = _released.TrySetResult();

        [Activity]
        public async Task<int> Pass()
        {
            _ = _cut.TrySetResult();
            await _released.Task.WaitAsync(ActivityExecutionContext.Current.WorkerShutdownToken);
            return 0;
        }
    }

    private static GraphNode Node(string id) => new(NodeId.From(id), "run_workflow", Title: null, [], OnFailure: null);

    private static Task<int> Pass() => Workflow.ExecuteActivityAsync((HangingPass a) => a.Pass(), new ActivityOptions { StartToCloseTimeout = TimeSpan.FromSeconds(2), RetryPolicy = new() { MaximumAttempts = 1 } });

    private static GraphBlockOutcome Answer(string output) => new(NodeRunStatus.Succeeded, Input: null, output, ["out"], Error: null);

    /// <summary>As the earlier build ran it: a cut wait fails, and no patch is asked for.</summary>
    [Workflow("UpgradedRun")]
    private sealed class RunBeforeTheUpdate
    {
        [WorkflowQuery]
        public bool Parked { get; private set; }

        [WorkflowRun]
        public async Task<string> Run()
        {
            try
            {
                _ = await Pass();
            }
            catch (ActivityFailureException)
            {
                Parked = true;
            }

            await Workflow.WaitConditionAsync(() => !Parked);
            return string.Empty;
        }
    }

    [Workflow]
    private sealed class UpgradedRun
    {
        private Later? _later;

        [WorkflowQuery]
        public bool Parked { get; private set; }

        [WorkflowSignal]
        public Task GoOn(Later later)
        {
            _later = later;
            return Task.CompletedTask;
        }

        [WorkflowRun]
        public async Task<string> Run()
        {
            var old = "ended";
            try
            {
                _ = await Pass();
            }
            catch (ActivityFailureException e) when (RunWorkflowWait.CutFirst(Node("first"), 0, e))
            {
                old = "waited on";
            }
            catch (ActivityFailureException)
            {
                old = "failed";
                Parked = true;
            }

            await Workflow.WaitConditionAsync(() => _later is not null);
            var (cutAgain, laterNode, laterItem, type) = _later!;
            var later = cutAgain ? await (type == "command_gate" ? CutGateLater(laterNode, laterItem) : CutLater(laterNode, laterItem)) : await RunWorkflowWait.After(Node(laterNode), Answer("""{"runId":"build@1:7","stillOpen":true,"waitSeconds":1200}"""), Ended);
            return $"old: {old}; later: {(later.Status == NodeRunStatus.Succeeded ? later.Output : "failed")}";
        }

        private static Task<GraphBlockOutcome?> Ended() => Task.FromResult<GraphBlockOutcome?>(Answer("""{"status":"succeeded"}"""));

        private static async Task<GraphBlockOutcome> CutGateLater(string node, int item)
        {
            var gate = new GraphNode(NodeId.From(node), "command_gate", Title: null, [], OnFailure: null);
            try
            {
                _ = await Pass();
                return Answer("unexpected");
            }
            catch (ActivityFailureException e) when (CommandGateCut.Applies(gate, item, e))
            {
                return CommandGateCut.Outcome();
            }
            catch (ActivityFailureException e)
            {
                return new GraphBlockOutcome(NodeRunStatus.Failed, Input: null, Output: null, [], e.Message);
            }
        }

        private static async Task<GraphBlockOutcome> CutLater(string node, int item)
        {
            try
            {
                _ = await Pass();
                return Answer("unexpected");
            }
            catch (ActivityFailureException e) when (RunWorkflowWait.CutFirst(Node(node), item, e))
            {
                return await RunWorkflowWait.Passes(first: null, Ended);
            }
            catch (ActivityFailureException e)
            {
                return new GraphBlockOutcome(NodeRunStatus.Failed, Input: null, Output: null, [], e.Message);
            }
        }
    }
}
