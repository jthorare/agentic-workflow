using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Testing.Skills;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>A 'run_skill' step of a block that pushes says where its commits are when it fails.</summary>
[Lane(TestLane.Integration)]
public sealed class SkillKeptBranchTests
{
    private const string Note = "any commits stay on local branch ";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static JsonObject Skill() => new() { ["skill"] = "review", ["repo"] = "web", ["inputs"] = new JsonObject { ["pr"] = "1" }, ["timeout"] = "1h", ["reportVersion"] = 1 };

    private static async Task<(WorkflowRunId Run, string Error)> Fail(bool pushes, string? savedBranch)
    {
        var runtime = new FakeAgentNodeRuntime { SkillBlock = SkillFixtures.Review with { Pushes = pushes }, SkillBranch = savedBranch };
        await using var rig = await GraphRig.StartAsync(runtime);
        var workflow = await rig.Define(GraphRig.Spec("unlimited",
            [GraphRig.Node("start", "manual"), GraphRig.Node("fix", "run_skill", config: Skill())],
            [GraphRig.Edge("start", "fix")]));
        var run = (await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.Unlimited, """{"kind":"manual"}""")).RunId;
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);
        runtime.EndSkill(new SkillNodeEnded(AgentSessionState.Live, Outcome: null, Outputs: null, Failure: "git rejected the push"));
        _ = await rig.Final(run, TimeSpan.FromMinutes(2));
        var row = (await rig.Runs.NodeRuns(run, Token)).Value.Single(static r => string.Equals(r.NodeId.Value, "fix", StringComparison.Ordinal));
        return (run, row.Error ?? string.Empty);
    }

    [Fact]
    public async Task A_pushing_block_that_fails_names_the_work_branch_of_its_node()
    {
        var (run, error) = await Fail(pushes: true, savedBranch: null);

        Assert.Contains(Note + NodeRunAddress.Of(run, NodeId.From("fix"), 0).WorkBranch, error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_continued_pushing_block_that_fails_names_the_saved_branch()
    {
        var (_, error) = await Fail(pushes: true, savedBranch: "work/saved");

        Assert.Contains(Note + "work/saved", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_block_that_does_not_push_fails_without_the_note()
    {
        var (_, error) = await Fail(pushes: false, savedBranch: null);

        Assert.Contains("git rejected the push", error, StringComparison.Ordinal);
        Assert.DoesNotContain(Note, error, StringComparison.Ordinal);
    }
}
