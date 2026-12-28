using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Workflows;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.StartSession;

namespace Aw.Sindri.Tests.Launch;

/// <summary>Which agent runs a workflow step (L21).</summary>
[Lane(TestLane.Unit)]
public sealed class StepAgentsTests
{
    private static readonly AgentNodeRef _node = new(WorkflowRunId.From("nightly@1:1"), NodeId.From("fix"), ItemIndex: 0) { Ordered = true };

    private readonly FakeStartChecks _checks = new();
    private LaunchRow? _recorded;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<Result<StepAgent>> For(string? agent = null, string? use = null, bool ordered = true, params string[] readOnly)
    {
        var profile = new SindriProfile(1, "thor", Workflow: new WorkflowSettings(Agent: new WorkflowAgentSettings(Target: AgentId.From("codex")) { Use = use }));
        var approved = new InMemoryProfiles();
        _ = await approved.Save(new LoadedProfile(profile, ProfileHashing.Of("profile"u8), "/home/profile.yaml"), Token);
        var picker = new AgentPicker(new AgentCatalog([AgentEntries.ClaudeCode, AgentEntries.Codex, AgentEntries.Antigravity]), _checks, approved);
        var config = new RunAgentConfig("web", readOnly, agent, "Fix it", new Dictionary<string, string>(StringComparer.Ordinal), TimeSpan.FromMinutes(30), [], Wall: null);
        return await new StepAgents(approved, picker, new OneLaunch(_recorded)).For(config, _node with { Ordered = ordered }, Token);
    }

    [Fact]
    public async Task New_step_without_an_agent_starts_on_Gemini_Neon_also_when_the_profile_names_another_target()
    {
        var step = (await For()).Value;

        Assert.Equal("antigravity", step.Run.Agent);
        Assert.Equal("neon", AgentOrder.Family(AgentId.From("antigravity")));
        Assert.Equal("Antigravity is the first agent of the order that can start here.", step.Chosen);
    }

    [Fact]
    public async Task Agent_that_is_missing_or_signed_out_is_skipped_and_the_step_says_why()
    {
        _ = _checks.NotInstalled.Add("antigravity");
        _ = _checks.NotSignedIn.Add("claude-code");

        var step = (await For()).Value;

        Assert.Equal("codex", step.Run.Agent);
        Assert.Equal("Antigravity is not installed, Claude Code is not signed in, so Codex was taken.", step.Chosen);
    }

    [Fact]
    public async Task Agent_outside_the_list_is_never_started() => Assert.Equal("claude-code", (await For(use: "claude-code")).Value.Run.Agent);

    [Fact]
    public async Task Agent_named_on_the_step_wins()
    {
        var step = (await For(agent: "cursor")).Value;

        Assert.Equal("cursor", step.Run.Agent);
        Assert.Null(step.Chosen);
    }

    [Fact]
    public async Task A_step_that_only_reads_other_repos_goes_to_Claude_Code()
    {
        var step = (await For(readOnly: "docs")).Value;

        Assert.Equal("claude-code", step.Run.Agent);
        Assert.Equal("Antigravity is not able to keep other repos read-only, so Claude Code was taken.", step.Chosen);
    }

    [Fact]
    public async Task A_retry_keeps_the_agent_its_launch_already_has()
    {
        _recorded = Row(NodeRunAddress.Of(_node.Run, _node.Node, 0).Launch(), "codex");

        Assert.Equal("codex", (await For()).Value.Run.Agent);
    }

    [Fact]
    public async Task A_run_from_before_the_order_is_left_to_the_profiles_target() => Assert.Null((await For(ordered: false)).Value.Run.Agent);

    [Fact]
    public async Task With_no_agent_that_can_start_the_step_says_each_reason()
    {
        _checks.Installed = false;

        var refused = await For(use: "codex");

        Assert.True(refused.IsError);
        Assert.Equal(SindriErrors.LaunchAgentMissing.Code, refused.Error.Code);
        Assert.Contains("Codex is not installed", refused.Error.Message, StringComparison.Ordinal);
    }

    private static LaunchRow Row(LaunchId launch, string agent) => new(
        launch, A.FirstItemId, Repo: null, LaunchMode.Open, AgentId.From(agent), "engine", LaunchState.Started, DateTimeOffset.UnixEpoch, OutcomeAt: null, Code: null, Message: null, Stage: null,
        SessionId: null, ReportedSessionId: null, TabTitle: null, Viewer: null, Late: false, Attach: null, CatalogSource: null, ArgvHash: null, Ended: null, new LaunchStep(), Sequence: 1);

    private sealed class OneLaunch(LaunchRow? row) : ILaunchViews
    {
        public ValueTask<Result<LaunchRow?>> Get(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(row is { } known && known.Id == launch ? known : null));

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForItem(ItemId item, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForRepo(RepoName repo, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> Since(DateTimeOffset since, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
