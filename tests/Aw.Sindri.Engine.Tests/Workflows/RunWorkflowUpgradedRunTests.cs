using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Infrastructure.Workflows;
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
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_later_wait_of_a_run_with_an_old_cut_wait_goes_on_until_it_has_the_answer(bool cutAgain)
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
                    var started = await client.StartWorkflowAsync((UpgradedRun w) => w.Run(cutAgain), new WorkflowOptions(Queue, Queue));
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
        var answer = await after.ExecuteAsync(
            async () =>
            {
                await run.SignalAsync(w => w.GoOn());
                return await run.GetResultAsync();
            },
            Token);

        Assert.Equal("""old: failed; later: {"status":"succeeded"}""", answer);
    }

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
        private bool _parked;

        [WorkflowQuery]
        public bool Parked => _parked;

        [WorkflowRun]
        public async Task<string> Run(bool cutAgain)
        {
            try
            {
                _ = await Pass();
            }
            catch (ActivityFailureException)
            {
                _parked = true;
            }

            await Workflow.WaitConditionAsync(() => !_parked);
            return string.Empty;
        }
    }

    [Workflow]
    private sealed class UpgradedRun
    {
        private bool _parked;
        private bool _go;

        [WorkflowQuery]
        public bool Parked => _parked;

        [WorkflowSignal]
        public Task GoOn()
        {
            _go = true;
            return Task.CompletedTask;
        }

        [WorkflowRun]
        public async Task<string> Run(bool cutAgain)
        {
            var old = "ended";
            try
            {
                _ = await Pass();
            }
            catch (ActivityFailureException e) when (RunWorkflowWait.CutFirst(Node("first"), e))
            {
                old = "waited on";
            }
            catch (ActivityFailureException)
            {
                old = "failed";
                _parked = true;
            }

            await Workflow.WaitConditionAsync(() => _go);
            var later = cutAgain ? await CutLater() : await RunWorkflowWait.After(Node("second"), Answer("""{"runId":"build@1:7","stillOpen":true,"waitSeconds":600}"""), Ended);
            return $"old: {old}; later: {(later.Status == NodeRunStatus.Succeeded ? later.Output : "failed")}";
        }

        private static Task<GraphBlockOutcome?> Ended() => Task.FromResult<GraphBlockOutcome?>(Answer("""{"status":"succeeded"}"""));

        private static async Task<GraphBlockOutcome> CutLater()
        {
            try
            {
                _ = await Pass();
                return Answer("unexpected");
            }
            catch (ActivityFailureException e) when (RunWorkflowWait.CutFirst(Node("second"), e))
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
