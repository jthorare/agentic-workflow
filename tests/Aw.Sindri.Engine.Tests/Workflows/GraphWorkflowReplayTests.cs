using Aw.Kernel.Testing;
using Temporalio.Common;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>Replay recorded GraphWorkflow and GraphIteration histories without starting a Temporal server.</summary>
[Lane(TestLane.Unit)]
public sealed class GraphWorkflowReplayTests
{
    private const string BeforeSlotWait = "graph-agent-timeout-before-slot-wait.json";

    [Theory]
    // A command cut in the main walk and in a for_each child, recorded with a three-second limit.
    [InlineData("command-gate-cut.json")]
    [InlineData("command-gate-cut-item.json")]
    // Child waits recorded before additional passes, including a lost worker and a cut inside for_each.
    [InlineData("run-workflow-wait-before-passes.json")]
    [InlineData("run-workflow-cut-before-passes.json")]
    [InlineData("run-workflow-cut-before-passes-item.json")]
    [InlineData("run-workflow-stopped-before-passes.json")]
    [InlineData(BeforeSlotWait)]
    public async Task Saved_production_histories_replay_deterministically(string fixture)
    {
        var json = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Workflows", "Fixtures", fixture), TestContext.Current.CancellationToken);
        if (string.Equals(fixture, BeforeSlotWait, StringComparison.Ordinal))
        {
            Assert.DoesNotContain("graph-slot-wait-1", json, StringComparison.Ordinal);
        }

        var replayer = GraphReplay.Replayer();
        var result = await replayer.ReplayWorkflowAsync(WorkflowHistory.FromJson("recorded", json), throwOnReplayFailure: false, TestContext.Current.CancellationToken);

        Assert.Null(result.ReplayFailure);
    }
}
