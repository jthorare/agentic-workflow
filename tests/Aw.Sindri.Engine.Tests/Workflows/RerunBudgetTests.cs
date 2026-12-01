using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>
/// A re-run from a step and the run's token budget (#4550): the steps the re-run copied from its source run count toward the total, so the walk refuses
/// a step by the same total the run page shows (the sum of every node run's usage, copied ones included).
/// </summary>
[Lane(TestLane.Integration)]
public sealed class RerunBudgetTests
{
    private static readonly JsonObject _ask = new() { ["prompt"] = "Say hi" };

    [Fact]
    public async Task A_re_run_from_a_step_starts_its_total_at_what_the_copied_steps_used()
    {
        await using var rig = await GraphRig.StartAsync();
        rig.Model.TokensPerAnswer = 600;
        var chain = GraphRig.Spec("unlimited",
            [GraphRig.Node("start", "manual"), GraphRig.Node("a", "prompt", config: (JsonObject)_ask.DeepClone()), GraphRig.Node("b", "prompt", config: (JsonObject)_ask.DeepClone()), GraphRig.Node("c", "prompt", config: (JsonObject)_ask.DeepClone())],
            [GraphRig.Edge("start", "a"), GraphRig.Edge("a", "b"), GraphRig.Edge("b", "c")]);
        var spec = chain with { Budget = new GraphBudget(1000) };
        var workflow = await rig.Define(spec);
        var first = await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.Unlimited, """{"kind":"manual"}""");
        Assert.Equal(WorkflowRunStatus.Failed, (await rig.Final(first.RunId, TimeSpan.FromMinutes(2))).Status);   // a 600, b starts at 600 and ends at 1200, c is refused
        Assert.Equal(2, rig.Model.Calls);

        var rerun = await rig.Rerun(first.RunId, "b");
        var run = await rig.Final(rerun.Run, TimeSpan.FromMinutes(2));
        var rows = (await rig.Runs.NodeRuns(rerun.Run, TestContext.Current.CancellationToken)).Value.ToDictionary(static r => r.NodeId.Value, StringComparer.Ordinal);

        Assert.Equal(["start", "a"], rerun.Restored);
        Assert.Equal(WorkflowRunStatus.Failed, run.Status);
        Assert.StartsWith("SND-GRAPH-135: ", rows["c"].Error, StringComparison.Ordinal);   // why: a's 600 counts, so b ends the walk's total at 1200 and c does not start
        Assert.Contains("1200 of its 1000", rows["c"].Error, StringComparison.Ordinal);
        Assert.Equal(1200L, rows.Values.Sum(static r => NodeRunUsage.Tokens(r.Usage)));   // why: the run page's sum is the same 1200 the walk refused c by
        Assert.Equal(3, rig.Model.Calls);   // a once in the first run, b once in each run
    }
}
