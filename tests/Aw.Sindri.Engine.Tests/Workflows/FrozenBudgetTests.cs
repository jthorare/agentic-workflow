using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Features.GetWorkflowRun;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>A run's budget is the one it started with (#4550): the profile can change afterwards, and the run page still shows the cap the walk used.</summary>
[Lane(TestLane.Integration)]
public sealed class FrozenBudgetTests
{
    [Fact]
    public async Task The_run_page_shows_the_budget_the_run_started_with_not_the_profiles_now()
    {
        await using var rig = await GraphRig.StartAsync();
        rig.Model.TokensPerAnswer = 10;
        rig.Budgets.Tokens = 1000;
        var spec = GraphRig.Spec("unlimited",
            [GraphRig.Node("start", "manual"), GraphRig.Node("ask", "prompt", config: new JsonObject { ["prompt"] = "Say hi" })],
            [GraphRig.Edge("start", "ask")]);
        var workflow = await rig.Define(spec);
        var started = await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.Unlimited, """{"kind":"manual"}""");
        Assert.Equal(WorkflowRunStatus.Succeeded, (await rig.Final(started.RunId, TimeSpan.FromMinutes(2))).Status);

        rig.Budgets.Tokens = 5000;   // the profile changes after the run started
        var service = new GetWorkflowRunService(rig.Runs, rig.Workflows, new FakeLaunchFiles(), new FakeAgentNodeControl(), rig.Budgets, rig.FrozenBudgets);
        var read = await service.Handle(new GetWorkflowRunRequest(started.RunId), TestContext.Current.CancellationToken);

        Assert.Equal(new RunTokens(Used: 10, Budget: 1000), read.Value.Tokens);
    }
}
