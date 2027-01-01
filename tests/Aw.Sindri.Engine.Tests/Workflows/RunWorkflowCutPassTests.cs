using Aw.Kernel.Testing;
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
/// A first pass that the server cuts at its time limit (issue 6979). The product's limit is an hour of real time, so a workflow of the test's own
/// gives the pass two seconds and then does what the walk does with the failure.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class RunWorkflowCutPassTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_first_pass_cut_at_its_time_limit_is_run_again()
    {
        var server = new SindriTimeSkippingServer();
        await server.InitializeAsync();
        await using var disposed = server.ConfigureAwait(true);
        var passes = new HangingPass();
        using var worker = new TemporalWorker(server.Environment.Client, new TemporalWorkerOptions("cut-pass").AddWorkflow<CutFirstPass>().AddAllActivities(passes));

        // why: released inside: ExecuteAsync returns only once the worker has shut down, and that waits for the running pass
        var answer = await worker.ExecuteAsync(
            async () =>
            {
                try
                {
                    return await server.Environment.Client.ExecuteWorkflowAsync((CutFirstPass w) => w.Run(), new WorkflowOptions("cut-pass", "cut-pass"));
                }
                finally
                {
                    passes.Release();
                }
            },
            Token);

        Assert.Equal("Succeeded after 2 passes", answer);
    }

    private sealed class HangingPass
    {
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _passes;

        public void Release() => _ = _released.TrySetResult();

        [Activity]
        public async Task<int> Pass()
        {
            var number = Interlocked.Increment(ref _passes);
            if (number == 1)
            {
                await _released.Task.WaitAsync(ActivityExecutionContext.Current.WorkerShutdownToken);
            }

            return number;
        }
    }

    [Workflow]
    private sealed class CutFirstPass
    {
        private static readonly ActivityOptions _short = new() { StartToCloseTimeout = TimeSpan.FromSeconds(2), RetryPolicy = new() { MaximumAttempts = 1 } };

        [WorkflowRun]
        public async Task<string> Run()
        {
            var node = GraphRig.Node("call", "run_workflow");
            var passes = 0;
            async Task<GraphBlockOutcome?> Pass()
            {
                passes = await Workflow.ExecuteActivityAsync((HangingPass a) => a.Pass(), _short);
                return new GraphBlockOutcome(NodeRunStatus.Succeeded, Input: null, "{}", ["out"], Error: null);
            }

            try
            {
                _ = await Pass();
            }
            catch (ActivityFailureException e) when (RunWorkflowWait.CutFirst(node, 0, e))
            {
                var outcome = await RunWorkflowWait.Passes(first: null, Pass);
                return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{outcome.Status} after {passes} passes");
            }

            return "the first pass was not cut";
        }
    }
}
