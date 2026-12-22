using System.Text.Json.Nodes;
using Aw.Context.Testing.Engine;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Forge;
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

    [Theory]
    [InlineData("wf/build/2-1/work", "main", "acme/web", "wf/build/2-1/work")]
    [InlineData("main", "main", "acme/web", null)]
    [InlineData("wf/build/2-1/work", "main", "forker/web", null)]
    public async Task SkillNodeLaunching_resolves_PR_head_branch_for_same_repo_non_protected_PRs_only(
        string headRef,
        string baseRef,
        string headRepo,
        string? expectedBranch)
    {
        var config = new JsonObject
        {
            ["skill"] = "pr-champion",
            ["repo"] = "web",
            ["timeout"] = "1h",
            ["inputs"] = new JsonObject { ["pr"] = "5714" },
        };
        var pulls = new StubPullRequests(new PullView(
            "https://github.com/acme/web/pull/5714",
            PullState.Open,
            "abc123",
            Mergeable: true,
            ReviewDecision: null,
            UnresolvedThreads: 0,
            new PullChecks(PullChecksState.Failing, "abc123", ["ci"], Passed: 0, Pending: 0),
            [],
            baseRef,
            HeadRef: headRef,
            HeadRepo: headRepo));
        var repos = new StubForgeRepos(new PullRepo("github.com", "acme", "web"));
        var (_, skillLaunching, launcher, runId, nodeId) = await Setup(
            new GraphNode(NodeId.From("skill"), "run_skill", Title: null, config, OnFailure: null),
            repoAllowPush: true,
            WorkflowRunMode.Live,
            new SkillPrResolver(pulls, repos));

        _ = await skillLaunching.Launch(new AgentNodeRef(runId, nodeId, ItemIndex: 0), Token);

        var request = Assert.Single(launcher.Requests);
        Assert.Equal(expectedBranch, request.PrHeadBranch);
    }

    private const string Reviewed = "2baeb6001a000000000000000000000000000000";
    private const string Fixed = "66c6e3a495000000000000000000000000000000";

    [Theory]
    [InlineData(Reviewed, true)]
    [InlineData("7777777777777777777777777777777777777777", true)]
    [InlineData(Fixed, false)]
    public async Task A_second_review_waits_until_the_PR_head_matches_the_local_fix(string head, bool waiting)
    {
        var config = new JsonObject
        {
            ["skill"] = "review",
            ["repo"] = "web",
            ["timeout"] = "1h",
            ["inputs"] = new JsonObject { ["pr"] = "5750" },
        };
        var pulls = new StubPullRequests(new PullView(
            "https://github.com/acme/web/pull/5750", PullState.Open, head, Mergeable: true, ReviewDecision: null, UnresolvedThreads: 0,
            new PullChecks(PullChecksState.Passing, head, [], Passed: 1, Pending: 0), [], "main", HeadRef: "feature", HeadRepo: "acme/web"));
        var repos = new StubForgeRepos(new PullRepo("github.com", "acme", "web"));
        var (_, launching, launcher, runId, nodeId) = await Setup(
            new GraphNode(NodeId.From("review_2"), "run_skill", Title: null, config),
            repoAllowPush: false, WorkflowRunMode.Live, new SkillPrResolver(pulls, repos), afterFix: true);

        var result = await launching.Launch(new AgentNodeRef(runId, nodeId, ItemIndex: 0), Token);

        Assert.Equal(waiting, result.Started.Launched.Waiting);
        if (waiting)
        {
            Assert.Empty(launcher.Requests);
        }
        else
        {
            _ = Assert.Single(launcher.Requests);
        }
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
        string mode,
        SkillPrResolver? prResolver = null,
        bool afterFix = false)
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
        var runId = WorkflowRunId.Of(slug, revision: 1, occurrence: 1);
        var options = string.Equals(mode, WorkflowRunMode.Test, StringComparison.Ordinal) ? """{"withAgents":true}""" : null;
        _ = (await runs.Insert(new WorkflowRun(runId, id, Revision: 1, """{"kind":"manual"}""", WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, slice.Clock.GetUtcNow(), EndedAt: null, Mode: mode, TestOptions: options), Token)).Value;
        if (afterFix)
        {
            spec = await RecordFix(spec, node, runs, runId);
        }

        _ = (await workflows.Create(id, slug, spec, "owner", Token)).Value;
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
        var prChampion = SkillFixtures.Review with { Name = "pr-champion", Pushes = true };
        var skillLaunching = new SkillNodeLaunching(reading, agentLaunching, workflows, new SkillBlocksStub(SkillFixtures.BugFixOrchestrator, SkillFixtures.Review, prChampion), new GraphModelPortAdapter(new FakeModelPort()), starting) { PrResolver = prResolver };
        return (agentLaunching, skillLaunching, launcher, runId, node.Id);
    }

    private static async Task<GraphSpec> RecordFix(GraphSpec spec, GraphNode node, InMemoryWorkflowRunStore runs, WorkflowRunId runId)
    {
        var first = node with { Id = NodeId.From("review_1") };
        var fix = node with { Id = NodeId.From("fix_1"), Config = node.Config.DeepClone().AsObject() };
        fix.Config["skill"] = "address-review";
        spec = spec with
        {
            Nodes = [spec.Nodes[0], first, fix, node],
            Edges = [new GraphEdge(spec.Nodes[0].Id, Output: null, first.Id), new GraphEdge(first.Id, "needsChanges", fix.Id), new GraphEdge(fix.Id, "done", node.Id)],
        };
        var reviewOutput = new JsonObject { ["status"] = "succeeded", ["outcome"] = "needsChanges", ["commit"] = Reviewed };
        var fixOutput = new JsonObject
        {
            ["status"] = "succeeded",
            ["outcome"] = "done",
            ["commit"] = Fixed,
            ["branch"] = "wf/drafts/1-1/work",
            ["usage"] = new JsonObject { ["emptyDiff"] = false },
        };
        _ = (await runs.RecordNodeRun(new NodeRun(runId, first.Id, 0, NodeRunStatus.Succeeded, first.Config.ToJsonString(), reviewOutput.ToJsonString(), Truncated: false, Error: null, Usage: null), Token)).Value;
        _ = (await runs.RecordNodeRun(new NodeRun(runId, fix.Id, 0, NodeRunStatus.Succeeded, fix.Config.ToJsonString(), fixOutput.ToJsonString(), Truncated: false, Error: null, Usage: null), Token)).Value;
        return spec;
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

    private sealed class StubForgeRepos(PullRepo repo) : IForgeRepos
    {
        public ValueTask<Result<PullRepo>> OfWorkspace(string workspace, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(repo));
    }

    private sealed class StubPullRequests(PullView view) : IPullRequests
    {
        public ValueTask<Result<PullView>> Get(string link, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(view));

        public ValueTask<Result<string>> CheckLog(string link, string check, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<PullPushOutcome>> Push(PullPush push, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<int>> RerunChecks(string link, string sha, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<string>> Self(CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<PullThread>>> Threads(string link, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<PullMergeOutcome>> Merge(PullMerge request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<PullDelivery>> Reply(PullReply request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<PullDelivery>> React(PullReaction request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<PullPushOutcome>> PushBranch(PullBranchPush push, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<OpenedPull?>> Find(FindPull query, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<OpenedPull>> Open(OpenPull request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<Unit>> Update(string link, string? title, string? body, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<Unit>> Retarget(string link, string newBase, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<string>> DefaultBranch(PullRepo repo, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<PullDigest>>> Digest(IReadOnlyList<string> links, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<PullFiles>> Files(string link, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<string>> FileText(string link, string path, string sha, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<PullReviewOutcome>> SubmitReview(PullReview review, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<Core.Reviews.Readiness.ObservedPull>> Observe(string link, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
