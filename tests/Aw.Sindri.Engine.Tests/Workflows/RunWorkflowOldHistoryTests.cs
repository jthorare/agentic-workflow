using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Workflows;
using Temporalio.Common;
using Temporalio.Worker;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>A run that began under the build before long waits (issue 6979) goes on: its history replays on this build.</summary>
[Lane(TestLane.Unit)]
public sealed class RunWorkflowOldHistoryTests
{
    // recorded from the build before the change: manual, then run_workflow with 'wait', to the end
    [Fact]
    public async Task A_history_of_a_waiting_run_workflow_from_before_the_passes_replays()
    {
        var json = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Workflows", "Fixtures", "run-workflow-wait-before-passes.json"), TestContext.Current.CancellationToken);
        var replayer = new WorkflowReplayer(new WorkflowReplayerOptions().AddWorkflow<GraphWorkflow>());

        var result = await replayer.ReplayWorkflowAsync(WorkflowHistory.FromJson("recorded", json), throwOnReplayFailure: false, TestContext.Current.CancellationToken);

        Assert.Null(result.ReplayFailure);
    }
}
