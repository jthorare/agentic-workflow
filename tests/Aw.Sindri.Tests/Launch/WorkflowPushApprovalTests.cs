using System.Text.Json.Nodes;
using Aw.Context.Testing.Engine;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Host.Models;
using Aw.Sindri.Infrastructure.Workflows;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Skills;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Graph.Blocks;

namespace Aw.Sindri.Tests.Launch;

/// <summary>Owner-approved sandbox push gating in <see cref="AgentNodeLaunching"/> and <see cref="SkillNodeLaunching"/>.</summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowPushApprovalTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true, true, WorkflowRunMode.Live, true)]
    [InlineData(true, false, WorkflowRunMode.Live, false)]
    [InlineData(true, null, WorkflowRunMode.Live, false)]
    [InlineData(false, true, WorkflowRunMode.Live, false)]
    [InlineData(true, true, WorkflowRunMode.Test, false)]
    public async Task AgentNodeLaunching_grants_push_only_when_both_node_and_profile_approve_on_live_runs(
        bool nodeAllowPush,
        bool? repoAllowPush,
        string mode,
        bool expectedApproved)
    {
        var config = new JsonObject { ["repo"] = "web", ["prompt"] = "Ship fix", ["allowPush"] = nodeAllowPush };
        var launcher = await LaunchAgent(config, repoAllowPush, mode);

        var request = Assert.Single(launcher.Requests);
        Assert.Equal(expectedApproved, request.GithubPushApproved);
        Assert.Equal(expectedApproved ? GithubCredentials.AgentApp : null, request.Step!.Policy!.Github);
        Assert.Equal(expectedApproved, request.Step.Policy.AllowedTools.Contains("Bash(git push:*)", StringComparer.Ordinal));
        Assert.Equal(expectedApproved, request.Step.Policy.AllowedTools.Contains("Bash(gh pr:*)", StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("bug-fix-orchestrator", true, WorkflowRunMode.Live, true)]
    [InlineData("bug-fix-orchestrator", false, WorkflowRunMode.Live, false)]
    [InlineData("bug-fix-orchestrator", null, WorkflowRunMode.Live, false)]
    [InlineData("review", true, WorkflowRunMode.Live, false)]
    [InlineData("bug-fix-orchestrator", true, WorkflowRunMode.Test, false)]
    public async Task SkillNodeLaunching_grants_push_only_for_pushing_skills_with_repo_approval_on_live_runs(
        string skill,
        bool? repoAllowPush,
        string mode,
        bool expectedApproved)
    {
        var inputs = skill == "review" ? new JsonObject { ["pr"] = "42" } : new JsonObject { ["bug"] = "42" };
        var config = new JsonObject { ["skill"] = skill, ["repo"] = "web", ["timeout"] = "1h", ["inputs"] = inputs };
        var launcher = await LaunchSkill(config, repoAllowPush, mode);

        var request = Assert.Single(launcher.Requests);
        Assert.Equal(expectedApproved, request.GithubPushApproved);
        Assert.Equal(expectedApproved ? GithubCredentials.AgentApp : null, request.Step!.Policy!.Github);
        Assert.Equal(expectedApproved, request.Task!.HostGroups.Contains("github", StringComparer.Ordinal));
        Assert.Equal(expectedApproved, request.Step.Policy.AllowedTools.Contains("Bash(git push:*)", StringComparer.Ordinal));
    }

    private static async Task<FakeLauncher> LaunchAgent(JsonObject nodeConfig, bool? repoAllowPush, string mode)
    {
        var (launching, _, launcher, runId, nodeId) = await Setup(new GraphNode(NodeId.From("agent"), "run_agent", Title: null, nodeConfig, OnFailure: null), repoAllowPush, mode);
        _ = await launching.Launch(new AgentNodeRef(runId, nodeId, ItemIndex: 0), Token);
        return launcher;
    }

    private static async Task<FakeLauncher> LaunchSkill(JsonObject nodeConfig, bool? repoAllowPush, string mode)
    {
        var (_, skillLaunching, launcher, runId, nodeId) = await Setup(new GraphNode(NodeId.From("skill"), "run_skill", Title: null, nodeConfig, OnFailure: null), repoAllowPush, mode);
        _ = await skillLaunching.Launch(new AgentNodeRef(runId, nodeId, ItemIndex: 0), Token);
        return launcher;
    }

    private static async Task<(AgentNodeLaunching Agent, SkillNodeLaunching Skill, FakeLauncher Launcher, WorkflowRunId RunId, NodeId NodeId)> Setup(
        GraphNode node,
        bool? repoAllowPush,
        string mode)
    {
        var slice = new SliceHarness();
        _ = await slice.HoldLease();
        var workflows = new InMemoryWorkflowStore(slice.Clock);
        var runs = new InMemoryWorkflowRunStore(slice.Clock);
        var id = WorkflowId.From("WF-00000000000000000000000000000002");
        var slug = WorkflowSlug.From("push-test");
        var spec = new GraphSpec(Version: 1, "Push test", Description: null, "unlimited", Resources: null,
            [new GraphNode(NodeId.From("start"), "manual", Title: null, [], OnFailure: null), node],
            [new GraphEdge(NodeId.From("start"), Output: null, node.Id)]);
        _ = (await workflows.Create(id, slug, spec, "owner", Token)).Value;
        var runId = WorkflowRunId.Of(slug, revision: 1, occurrence: 1);
        var options = string.Equals(mode, WorkflowRunMode.Test, StringComparison.Ordinal) ? """{"withAgents":true}""" : null;
        _ = (await runs.Insert(new WorkflowRun(runId, id, Revision: 1, """{"kind":"manual"}""", WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, slice.Clock.GetUtcNow(), EndedAt: null, Mode: mode, TestOptions: options), Token)).Value;
        var sandbox = repoAllowPush is { } allow
            ? new SandboxSettings(Repos: new Dictionary<string, SandboxRepoSettings>(StringComparer.Ordinal) { ["web"] = new(AllowPush: allow) })
            : null;
        var profile = new SindriProfile(1, "thor", Repos: [new RepoEntry("web", "/work/web")], Workflow: new WorkflowSettings(Agent: new WorkflowAgentSettings(Target: AgentId.From("claude-code"))), Sandbox: sandbox);
        var launcher = new FakeLauncher();
        var recorder = new AgentLaunchRecorder(slice.Store, slice.Held, slice.Events, new LaunchLiveness(), slice.Clock);
        var reading = new AgentNodeReading(runs, workflows, new GraphModelPortAdapter(new FakeModelPort()));
        var starting = new AgentLaunchStart(
            new AgentLaunchWaiting(launcher, new AgentRuntimeOptions(TimeSpan.FromSeconds(5)), recorder),
            recorder, new FakeRunDiff(), new AgentLaunchEnded(new NoLaunches(), new FakeAgentSessions(), new FakeSindriHome("/home/sindri"), slice.Store));
        var agentLaunching = new AgentNodeLaunching(reading, workflows, new Approved(new LoadedProfile(profile, ProfileHashing.Of("profile"u8), "/home/profile.yaml")), starting);
        var skillLaunching = new SkillNodeLaunching(reading, agentLaunching, workflows, new SkillBlocksStub(SkillFixtures.BugFixOrchestrator, SkillFixtures.Review), new GraphModelPortAdapter(new FakeModelPort()), starting);
        return (agentLaunching, skillLaunching, launcher, runId, node.Id);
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
