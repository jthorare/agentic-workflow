using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Infrastructure.Workflows.Scheduling;
using Temporalio.Activities;
using Temporalio.Client;
using Temporalio.Exceptions;
using Temporalio.Worker;
using Temporalio.Workflows;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>
/// A 'command_gate' step that the server cuts at its time limit, as after a sleep of the computer (issue 6979). The product's limit is an hour of real time and the
/// time-skipping server does not skip while an activity runs, so a workflow of the test's own gives the step two seconds and then does what the walk does with the failure.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class CommandGateCutTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_cut_command_leaves_by_failed_and_says_that_it_may_still_run()
    {
        var server = new SindriTimeSkippingServer();
        await server.InitializeAsync();
        await using var disposed = server.ConfigureAwait(true);
        var command = new HangingCommand();
        using var worker = new TemporalWorker(server.Environment.Client, new TemporalWorkerOptions("cut-gate").AddWorkflow<CutGate>().AddAllActivities(command));

        // why: released inside: ExecuteAsync returns only once the worker has shut down, and that waits for the running command
        var answer = await worker.ExecuteAsync(
            async () =>
            {
                try
                {
                    return await server.Environment.Client.ExecuteWorkflowAsync((CutGate w) => w.Run(), new WorkflowOptions("cut-gate", "cut-gate"));
                }
                finally
                {
                    command.Release();
                }
            },
            Token);

        var parts = answer.Split('|');
        Assert.Equal("Succeeded", parts[0]);
        Assert.Equal("failed", parts[1]);
        var output = JsonNode.Parse(parts[2])!;
        Assert.True(output["interrupted"]!.GetValue<bool>());
        Assert.True(output["executed"]!.GetValue<bool>());
        Assert.Equal(-1, output["exitCode"]!.GetValue<int>());
        Assert.Contains("may still be running", output["reason"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    private sealed class HangingCommand
    {
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Release() => _ = _released.TrySetResult();

        [Activity]
        public async Task<int> Command()
        {
            await _released.Task.WaitAsync(ActivityExecutionContext.Current.WorkerShutdownToken);
            return 0;
        }
    }

    [Workflow]
    private sealed class CutGate
    {
        private readonly GraphNode _node = new(NodeId.From("gate"), "command_gate", Title: null, [], OnFailure: null);

        [WorkflowRun]
        public async Task<string> Run()
        {
            try
            {
                _ = await Workflow.ExecuteActivityAsync((HangingCommand a) => a.Command(), new ActivityOptions { StartToCloseTimeout = TimeSpan.FromSeconds(2), RetryPolicy = new() { MaximumAttempts = 1 } });
                return "ended";
            }
            catch (ActivityFailureException e) when (CommandGateCut.Applies(_node, 0, e))
            {
                var cut = CommandGateCut.Outcome();
                return $"{cut.Status}|{string.Join(',', cut.Taken)}|{cut.Output}";
            }
        }
    }
}
