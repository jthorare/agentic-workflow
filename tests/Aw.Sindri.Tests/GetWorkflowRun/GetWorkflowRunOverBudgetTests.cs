using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Features.GetWorkflowRun;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Workflow;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.GetWorkflowRun;

/// <summary>
/// #4657: the run read's 'tokens.overBudget' says the run ended on its own budget (its own error is SND-GRAPH-135), so the app's red tokens line reads a flag and not the
/// error's text. A run whose called run ended on that run's budget did not end on its own.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class GetWorkflowRunOverBudgetTests
{
    private const string Refused = "SND-GRAPH-135: the run has used 548 of its 100-token budget, so 'ask' did not start";

    private static readonly WorkflowId _id = WorkflowId.From("WF-00000000000000000000000000000001");
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("morning-check");
    private static readonly WorkflowRunId _run = WorkflowRunId.Of(_slug, 1, 7);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("node 'ask' failed: " + Refused)]
    [InlineData("node 'ask' failed on item 2: " + Refused)]
    [InlineData(Refused)]
    public async Task A_run_whose_own_error_is_the_budget_refusal_is_over_budget(string error) => Assert.True((await Read(WorkflowRunStatus.Failed, error)).OverBudget);

    [Theory]
    [InlineData("node 'sub' failed: SND-GRAPH-102: the called run nightly@1:7 failed: node 'ask' failed: " + Refused)]
    [InlineData("node 'check' failed: SND-CODE-004: InvalidOperationException: " + Refused)]
    [InlineData("node 'agent' failed: SND-LAUNCH-003: the agent target 'claude-code' is not installed")]
    public async Task A_run_that_failed_for_another_reason_is_not_over_budget(string error) => Assert.False((await Read(WorkflowRunStatus.Failed, error)).OverBudget);

    [Fact]
    public async Task A_run_with_no_error_is_not_over_budget() => Assert.False((await Read(WorkflowRunStatus.Succeeded, error: null)).OverBudget);

    private static async Task<RunTokens> Read(WorkflowRunStatus status, string? error)
    {
        var clock = new FakeTimeProvider();
        var runs = new InMemoryWorkflowRunStore(clock);
        var workflows = new InMemoryWorkflowStore(clock);
        var spec = new GraphSpec(Version: 1, Name: "Morning check", Description: null, Concurrency: null, Resources: null,
            Nodes: [new GraphNode(NodeId.From("start"), "manual", Title: null, [])], Edges: []);
        _ = (await workflows.Create(_id, _slug, spec, "owner", Token)).Value;
        _ = (await runs.Insert(new WorkflowRun(_run, _id, 1, "{\"kind\":\"manual\"}", status, Outputs: null, error, ItemId: null, clock.GetUtcNow(), EndedAt: clock.GetUtcNow()), Token)).Value;
        var service = new GetWorkflowRunService(runs, workflows, new FakeLaunchFiles(), new FakeAgentNodeControl());

        var result = await service.Handle(new GetWorkflowRunRequest(_run), Token);

        Assert.True(result.IsSuccess);
        return result.Value.Tokens;
    }
}
