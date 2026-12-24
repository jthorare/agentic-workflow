using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>The finish of a real run calls Auto-move's settle step (issue 5567) once for a run that succeeded, and a step that fails does not fail or retry the finish.</summary>
[Trait("Lane", "integration")]
public sealed class GraphRunBoardOutcomeWiringTests
{
    [Fact]
    public async Task A_run_that_succeeds_settles_its_card_once_and_a_failed_settle_does_not_fail_the_run()
    {
        await using var rig = await GraphRig.StartAsync();
        rig.BoardOutcomes.Fail = SindriErrors.LedgerUnavailable.With("ledger.db: database or disk is full");
        var workflow = await rig.Define(GraphRig.Spec("unlimited", [GraphRig.Node("start", "manual"), GraphRig.Node("a", "echo")], [GraphRig.Edge("start", "a")]));

        var run = await rig.Final((await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.Unlimited)).RunId);

        Assert.Equal(WorkflowRunStatus.Succeeded, run.Status);
        for (var spin = 0; rig.BoardOutcomes.Runs.Count == 0 && spin < 500; spin++)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);   // the step runs after the run's status is final
        }

        await Task.Delay(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken);   // a retried finish would land a second call in this time
        Assert.Equal([run.Id.Value], rig.BoardOutcomes.Runs);
    }
}
