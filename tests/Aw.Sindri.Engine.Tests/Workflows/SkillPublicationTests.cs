using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Infrastructure.Workflows;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>
/// A node after an address-review node waits until the PR's head holds the fix (SND-REVIEW-HEAD): a finished session is no proof of a push. 'fix' stands for the address-review node, 'again' for the
/// review, gate or ask that follows it.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class SkillPublicationTests
{
    private const string Fix = "def4567";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static FakeAgentNodeRuntime Runtime(string commit = Fix) => new() { Publication = new PrPublication("/work/web", 5750), Commit = commit };

    private static async Task<WorkflowRunId> Start(GraphRig rig)
    {
        var config = new JsonObject { ["skill"] = "review", ["repo"] = "web", ["inputs"] = new JsonObject { ["pr"] = "5750" }, ["timeout"] = "2h" };
        var workflow = await rig.Define(GraphRig.Spec("unlimited",
            [GraphRig.Node("start", "manual"), GraphRig.Node("fix", "run_skill", config: config), GraphRig.Node("again", "collect", config: new JsonObject { ["value"] = "{{fix.commit}}" })],
            [GraphRig.Edge("start", "fix"), GraphRig.Edge("fix", "again")]));
        return (await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.Unlimited)).RunId;
    }

    private static async Task Finish(FakeAgentNodeRuntime runtime)
    {
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);
        runtime.EndSkill(new SkillNodeEnded(AgentSessionState.Live, "pass", "{}", Failure: null));
    }

    // The node's recorded wait, once the run has written it.
    private static async Task<JsonObject> Waiting(GraphRig rig)
    {
        for (var tries = 0; tries < 600; tries++)
        {
            var waiting = (await rig.Payloads("workflow.node.agent.changed")).FirstOrDefault(static p => string.Equals(p["state"]?.GetValue<string>(), "waiting-on-you", StringComparison.Ordinal));
            if (waiting is not null)
            {
                return waiting;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), Token);
        }

        throw new TimeoutException("the node never said it waits for publication");
    }

    [Theory]
    [InlineData("0123abc")]   // the push has not landed yet, was refused or failed: the head is the reviewed one
    [InlineData("7777777")]   // somebody else pushed: a new head that lacks the fix
    public async Task The_next_node_starts_only_once_the_PR_head_holds_the_fix(string head)
    {
        var runtime = Runtime();
        runtime.Head = new PrPublicationState(head, Holds: false);
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await Start(rig);
        await Finish(runtime);

        var waiting = await Waiting(rig);
        var reason = waiting["waitingOn"]!.GetValue<string>();
        Assert.Contains(Fix, reason, StringComparison.Ordinal);
        Assert.Contains(head, reason, StringComparison.Ordinal);
        Assert.Contains(NodeRunAddress.Of(run, NodeId.From("fix")).WorkBranch, reason, StringComparison.Ordinal);
        Assert.DoesNotContain("again", (await rig.NodeStatuses(run)).Keys);

        runtime.Head = new PrPublicationState(Fix, Holds: true);
        var final = await rig.Final(run);

        Assert.Equal(WorkflowRunStatus.Succeeded, final.Status);
        Assert.Equal(NodeRunStatus.Succeeded, (await rig.NodeStatuses(run))["again"]);
        Assert.Equal(Fix, Assert.Single(runtime.Checks).Commit);
        _ = Assert.Single(runtime.Launches);
    }

    [Fact]
    public async Task A_published_fix_goes_straight_on()
    {
        var runtime = Runtime();
        runtime.Head = new PrPublicationState(Fix, Holds: true);
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await Start(rig);
        await Finish(runtime);

        Assert.Equal(WorkflowRunStatus.Succeeded, (await rig.Final(run)).Status);
        Assert.DoesNotContain(await rig.Payloads("workflow.node.agent.changed"), static p => string.Equals(p["state"]?.GetValue<string>(), "waiting-on-you", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("0123abc", false, "noChange")]   // no commit, and the head is where the session started
    [InlineData("def4567", true, "prClosed")]
    public async Task A_node_with_nothing_to_review_succeeds_and_skips_its_default_edge(string commit, bool closed, string outcome)
    {
        var runtime = Runtime(commit);
        runtime.Head = new PrPublicationState("0123abc", Holds: !closed, closed);
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await Start(rig);
        await Finish(runtime);
        var final = await rig.Final(run);

        Assert.Equal(WorkflowRunStatus.Succeeded, final.Status);
        Assert.Equal(outcome, (await rig.NodeOutput(run, "fix"))!["outcome"]!.GetValue<string>());
        Assert.NotEqual(NodeRunStatus.Succeeded, (await rig.NodeStatuses(run)).GetValueOrDefault("again"));
    }

    [Fact]
    public async Task A_wait_that_gives_up_fails_the_node()
    {
        var runtime = new FakeAgentNodeRuntime { Publication = new PrPublication("/work/web", 5750), Commit = Fix, GivesUp = true };
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await Start(rig);
        await Finish(runtime);
        var final = await rig.Final(run);

        Assert.Equal(WorkflowRunStatus.Failed, final.Status);
        var row = (await rig.Runs.NodeRuns(run, Token)).Value.Single(static r => r.NodeId.Value == "fix");
        Assert.Contains("unpublished", row.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_run_waiting_for_publication_can_be_cancelled()
    {
        var runtime = Runtime();
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await Start(rig);
        await Finish(runtime);
        _ = await Waiting(rig);

        var final = await rig.Cancel(run, whenParked: false);

        Assert.Equal(WorkflowRunStatus.Cancelled, final.Status);
        Assert.NotEqual(NodeRunStatus.Succeeded, (await rig.NodeStatuses(run)).GetValueOrDefault("again"));
    }
}
