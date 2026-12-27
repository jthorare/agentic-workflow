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

    // recorded from the build before the change: a cut wait inside for_each and after it (block time limit 3 s), and a wait that a stopped worker ended
    [Theory]
    [InlineData("run-workflow-cut-before-passes.json")]
    [InlineData("run-workflow-cut-before-passes-item.json")]
    [InlineData("run-workflow-stopped-before-passes.json")]
    public async Task A_history_with_a_lost_wait_from_before_the_passes_replays(string fixture)
    {
        var json = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Workflows", "Fixtures", fixture), TestContext.Current.CancellationToken);
        var replayer = new WorkflowReplayer(new WorkflowReplayerOptions().AddWorkflow<GraphWorkflow>().AddWorkflow<GraphIterationWorkflow>());

        var result = await replayer.ReplayWorkflowAsync(WorkflowHistory.FromJson("recorded", json), throwOnReplayFailure: false, TestContext.Current.CancellationToken);

        Assert.Null(result.ReplayFailure);
    }
}
