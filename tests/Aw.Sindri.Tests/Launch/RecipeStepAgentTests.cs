using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Items;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Workflow.Blocks;
using Aw.Sindri.Core.Workflow.Engine;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Workflows;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.StartSession;

namespace Aw.Sindri.Tests.Launch;

/// <summary>The agent of a recipe's Step and of its second opinion (L21): setup no longer writes 'workflow.agent.target', so without it the agreed order gives the agent.</summary>
[Lane(TestLane.Unit)]
public sealed class RecipeStepAgentTests
{
    private static readonly AgentCatalog _catalog = new([AgentEntries.ClaudeCode, AgentEntries.Codex, AgentEntries.Antigravity]);
    private static readonly InstanceAddress _instance = InstanceAddress.From(A.FirstItemId.Value + "/scoping/1");
    private static readonly LaunchId _draft = LaunchId.From("LCH-" + new string('a', 32));

    private readonly FakeStartChecks _checks = new() { NotInstalled = { "antigravity" } };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<InMemoryProfiles> Profiles(string? target = null, string? use = null)
    {
        var profile = new SindriProfile(1, "thor", Repos: [new RepoEntry("web", "/work/web")], Workflow: new WorkflowSettings(Agent: new WorkflowAgentSettings(Target: target is null ? null : AgentId.From(target)) { Use = use }));
        var profiles = new InMemoryProfiles();
        _ = await profiles.Save(new LoadedProfile(profile, ProfileHashing.Of("profile"u8), "/home/profile.yaml"), Token);
        return profiles;
    }

    [Theory]
    [InlineData(null, "claude-code")]
    [InlineData("codex", "codex")]
    public async Task A_recipe_step_runs_on_the_target_else_on_the_first_of_the_order(string? target, string expected)
    {
        var profiles = await Profiles(target);
        var resolver = new AgentTargetResolver(profiles, new NoContents(), new WebRepo(), new AgentPicker(_catalog, _checks, profiles));

        var resolved = await resolver.Resolve(item: null, _instance, Token);

        Assert.True(resolved.IsSuccess, resolved.IsError ? resolved.Error.Message : null);
        Assert.Equal(expected, resolved.Value.Agent.Value);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task Without_a_target_agent_steps_run_when_an_agent_can_start(bool installed, int selected)
    {
        _checks.Installed = installed;
        var profiles = await Profiles();
        var selection = new AgentStepSelection(profiles, [new FakeLauncher()], new AgentPicker(_catalog, _checks, profiles));

        var steps = await selection.Selected([TestBlocks.Step("step.produce") with { Runtime = BlockRuntime.Agent }], Token);

        Assert.Equal(selected, steps.Value.Count);
    }

    [Fact]
    public async Task A_second_opinion_leaves_out_an_agent_this_computer_may_not_use()
    {
        var pick = new ChallengerPick(_catalog, new Drafted(), await Profiles(use: "claude-code, antigravity"));

        var picked = await pick.Pick(new ChallengerAsk(A.FirstItemId, _instance, LaunchId.From("LCH-" + new string('b', 32)), "draft", AgentId.From("claude-code")), Token);

        Assert.Equal("antigravity", picked.Value.Agent.Value);
    }

    private sealed class NoContents : IFactContents
    {
        public ValueTask<Result<ReadOnlyMemory<byte>>> Read(FactValue fact, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class WebRepo : IItemRepos
    {
        public ValueTask<Result<RepoName?>> RepoOf(ItemId item, CancellationToken cancellationToken) => ValueTask.FromResult<Result<RepoName?>>(RepoName.From("web"));

        public ValueTask<Result<bool>> Exists(ItemId item, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class Drafted : ILaunchViews
    {
        public ValueTask<Result<LaunchRow?>> Get(LaunchId launch, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForItem(ItemId item, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<IReadOnlyList<LaunchRow>>([new LaunchRow(
            _draft, item, Repo: null, LaunchMode.Open, AgentId.From("claude-code"), "engine", LaunchState.Started, DateTimeOffset.UnixEpoch, OutcomeAt: null, Code: null, Message: null, Stage: null,
            SessionId: null, ReportedSessionId: null, TabTitle: null, Viewer: null, Late: false, Attach: null, CatalogSource: null, ArgvHash: null, Ended: null, new LaunchStep(_instance, "draft", Attempt: 1), Sequence: 1)]));

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForRepo(RepoName repo, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> Since(DateTimeOffset since, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
