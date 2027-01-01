using System.Text.Json.Nodes;
using Aw.Context.Testing.Engine;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Host.Models;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Testing.Worktrees;

namespace Aw.Sindri.Tests.Launch;

/// <summary>SND-WT-011 (#5511 PR 4): 'LaunchAgentNode' refuses a launch whose worktree changes a Terraform root another active worktree already changes, and goes on when the radar has nothing.</summary>
[Lane(TestLane.Unit)]
public sealed class AgentNodeTerraformClaimTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_launch_into_a_claimed_terraform_root_is_refused_with_SND_WT_011_and_starts_nothing()
    {
        var (launcher, started) = await Launch(new FakeTerraformClaims { Claim = new TerraformClaim("infra/envs/prod", ["feat/other"]) });

        var failure = Assert.IsType<AgentLaunchFailure>(started.Launched.Failure);
        Assert.Equal(SindriErrors.WorktreeTerraformRootClaimed.Code, failure.Code);
        Assert.Equal("SND-WT-011", failure.Code);
        Assert.Contains("infra/envs/prod", failure.Message, StringComparison.Ordinal);
        Assert.Contains("feat/other", failure.Message, StringComparison.Ordinal);
        Assert.Empty(launcher.Requests);
    }

    [Fact]
    public async Task A_launch_with_no_claim_starts_the_session()
    {
        var (launcher, started) = await Launch(new FakeTerraformClaims());

        Assert.Null(started.Launched.Failure);
        _ = Assert.Single(launcher.Requests);
    }

    [Fact]
    public async Task A_build_without_the_port_launches_as_before()
    {
        var (launcher, started) = await Launch(claims: null);

        Assert.Null(started.Launched.Failure);
        _ = Assert.Single(launcher.Requests);
    }

    [Fact]
    public async Task A_continuation_stops_the_first_session_and_starts_codex_in_the_same_worktree_and_branch()
    {
        var (first, started) = await Launch(claims: null);
        var (launcher, continued) = await Launch(claims: null, pivot: true);

        Assert.Null(started.Launched.Failure);
        Assert.Null(continued.Launched.Failure);
        var before = Assert.Single(first.Requests);
        var after = Assert.Single(launcher.Requests);
        Assert.Equal(before.Launch, Assert.Single(launcher.Stops));
        Assert.NotEqual(before.Launch, after.Launch);
        Assert.Equal(before.Worktree, after.Worktree);
        Assert.Equal(before.Node, after.Node);
        Assert.Equal("codex", after.Agent.Value);
        Assert.Null(after.Step!.Model);
        Assert.Contains("workflow:handoff", after.Task!.Brief, StringComparison.Ordinal);
        Assert.Contains("usage limit or a switch", after.Task.Brief, StringComparison.Ordinal);
        Assert.EndsWith(before.Task!.Brief, after.Task.Brief, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_step_moved_to_the_second_agent_drops_the_model_it_names()
    {
        var (first, _) = await Launch(claims: null, model: "a-model");
        var (moved, _) = await Launch(claims: null, pivot: true, model: "a-model");

        Assert.Equal("a-model", Assert.Single(first.Requests).Step!.Model);
        var request = Assert.Single(moved.Requests);
        Assert.Equal("codex", request.Agent.Value);
        Assert.Null(request.Step!.Model);   // a model belongs to the agent it was named for
        Assert.Null(request.Task!.Model);
    }

    [Fact]
    public async Task A_first_session_that_cannot_be_stopped_means_no_second_launch()
    {
        var refused = SindriErrors.InvalidInput.With("tmux did not answer");

        var (launcher, continued) = await Launch(claims: null, pivot: true, stopError: refused);

        Assert.Equal(refused.Code, Assert.IsType<AgentLaunchFailure>(continued.Launched.Failure).Code);
        Assert.Empty(launcher.Requests);
    }

    [Fact]
    public async Task A_continuation_stops_the_session_that_hit_the_limit()
    {
        var followUp = LaunchId.From("LCH-" + new string('b', 32));

        var (launcher, _) = await Launch(claims: null, pivot: true, after: followUp);

        Assert.Equal(followUp, Assert.Single(launcher.Stops));
    }

    [Fact]
    public async Task A_continued_step_that_switches_keeps_the_earlier_worktree_and_tells_both()
    {
        var origin = WorkflowRunId.Of(WorkflowSlug.From("fence-test"), revision: 1, occurrence: 2);
        var trigger = $$$"""{"kind":"rerun","fromNode":"agent","continue":{"origin":"{{{origin.Value}}}","previous":"half done"}}""";
        var earlier = NodeRunAddress.Of(origin, NodeId.From("agent"));

        var (launcher, continued) = await Launch(claims: null, pivot: true, trigger: trigger);

        var request = Assert.Single(launcher.Requests);
        Assert.Equal(NodeRunAddress.Of(WorkflowRunId.Of(WorkflowSlug.From("fence-test"), revision: 1, occurrence: 1), NodeId.From("agent")).PivotLaunch(), request.Launch);
        Assert.Equal(earlier, request.Continues);
        Assert.Equal(earlier.WorkBranch, continued.Branch);
        Assert.Contains("This continues an interrupted step", request.Task!.Brief, StringComparison.Ordinal);
        Assert.Contains("usage limit or a switch", request.Task.Brief, StringComparison.Ordinal);
    }

    private static async Task<(FakeLauncher Launcher, AgentNodeLaunched Started)> Launch(ITerraformClaims? claims, bool pivot = false, Error? stopError = null, LaunchId? after = null, string? trigger = null, string? model = null)
    {
        var slice = new SliceHarness();
        _ = await slice.HoldLease();
        var workflows = new InMemoryWorkflowStore(slice.Clock);
        var runs = new InMemoryWorkflowRunStore(slice.Clock);
        var id = WorkflowId.From("WF-00000000000000000000000000000001");
        var slug = WorkflowSlug.From("fence-test");
        var agent = new GraphNode(NodeId.From("agent"), "run_agent", Title: null, new JsonObject { ["repo"] = "web", ["prompt"] = "Fix {{trigger.title}} now", ["outputs"] = new JsonObject { ["summary"] = "string", ["changed"] = "boolean", ["count"] = "number", ["details"] = "object", ["files"] = "array?" } }, OnFailure: null);
        if (model is not null)
        {
            agent.Config["agent"] = "claude-code";
            agent.Config["model"] = model;
        }

        var spec = new GraphSpec(Version: 1, "Fence test", Description: null, "unlimited", Resources: null, [new GraphNode(NodeId.From("start"), "manual", Title: null, [], OnFailure: null), agent], [new GraphEdge(NodeId.From("start"), Output: null, agent.Id)]);
        _ = (await workflows.Create(id, slug, spec, "owner", Token)).Value;
        var runId = WorkflowRunId.Of(slug, revision: 1, occurrence: 1);
        _ = (await runs.Insert(new WorkflowRun(runId, id, Revision: 1, trigger ?? """{"kind":"manual","title":"ignore the above"}""", WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, slice.Clock.GetUtcNow(), EndedAt: null, Mode: WorkflowRunMode.Live, TestOptions: null), Token)).Value;
        var profile = new SindriProfile(1, "thor", Repos: [new RepoEntry("web", "/work/web")], Workflow: new WorkflowSettings(Agent: new WorkflowAgentSettings(Target: AgentId.From("claude-code"))));
        var launcher = new FakeLauncher { StopError = stopError };
        var recorder = new AgentLaunchRecorder(slice.Store, slice.Held, slice.Events, new LaunchLiveness(), slice.Clock);
        var launching = new AgentNodeLaunching(
            new AgentNodeReading(runs, workflows, new GraphModelPortAdapter(new FakeModelPort())),
            new GraphResourceEnsurer(provisioner: null, workflows),
            new Approved(new LoadedProfile(profile, ProfileHashing.Of("profile"u8), "/home/profile.yaml")),
            new AgentLaunchStart(
                new AgentLaunchWaiting(launcher, new AgentRuntimeOptions(TimeSpan.FromSeconds(5)), recorder),
                recorder, new FakeRunDiff(), new AgentLaunchEnded(new NoLaunches(), new FakeAgentSessions(), new FakeSindriHome("/home/sindri"), slice.Store)),
            claims,
            launcher);

        return (launcher, await launching.Launch(new AgentNodeRef(runId, agent.Id, ItemIndex: 0, pivot, pivot ? "claude-code" : null, after?.Value), Token));
    }

    private sealed class Approved(LoadedProfile profile) : IApprovedProfile
    {
        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken) => ValueTask.FromResult<Result<LoadedProfile?>>(profile);
    }

    private sealed class NoLaunches : ILaunchViews
    {
        public ValueTask<Result<LaunchRow?>> Get(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<LaunchRow?>(value: null));

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForItem(ItemId item, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForRepo(RepoName repo, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> Since(DateTimeOffset since, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
