using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Workflows;
using Temporalio.Common;
using Temporalio.Worker;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>
/// The two places that take a cut 'command_gate' step (issue 6979), run by replay: the product's limit is an hour, so the histories were recorded from this code
/// with a limit of 3 s. One run has a cut step in its own walk, and its for_each child has one inside the loop. Without either catch the replay goes another way.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class CommandGateCutHistoryTests
{
    [Theory]
    [InlineData("command-gate-cut.json")]
    [InlineData("command-gate-cut-item.json")]
    public async Task A_history_with_a_cut_command_replays(string fixture)
    {
        var json = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Workflows", "Fixtures", fixture), TestContext.Current.CancellationToken);
        var replayer = new WorkflowReplayer(new WorkflowReplayerOptions().AddWorkflow<GraphWorkflow>().AddWorkflow<GraphIterationWorkflow>());

        var result = await replayer.ReplayWorkflowAsync(WorkflowHistory.FromJson("recorded", json), throwOnReplayFailure: false, TestContext.Current.CancellationToken);

        Assert.Null(result.ReplayFailure);
    }
}
