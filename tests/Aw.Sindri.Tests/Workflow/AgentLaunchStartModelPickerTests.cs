using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Instructions;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Infrastructure.Workflows;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Judge;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Skills;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.Workflow;

/// <summary>Graph node model picking via <see cref="AgentLaunchStart"/> and <see cref="ModelPicker.PickForNode"/>: Jev routing for 'run_agent' and 'run_skill', refusals, settings, and retry idempotency.</summary>
[Lane(TestLane.Unit)]
public sealed class AgentLaunchStartModelPickerTests
{
    private static readonly NodeRunAddress _address = NodeRunAddress.Of(WorkflowRunId.From("review-loop@1:3"), NodeId.From("check"));
    private static readonly AgentStepTarget _target = new(A.FirstItemId, AgentId.From("antigravity"), "/work/web", RepoName.From("web"));

    private static readonly ModelFacts[] _agyModels =
    [
        new("gemini-4-neon-high", "Gemini Neon (High)", ModelSource.Discovered),
        new("gemini-4-carbon-medium", "Gemini Carbon (Medium)", ModelSource.Discovered),
        new("gemini-4-hydrogen-low", "Gemini Hydrogen (Low)", ModelSource.Discovered),
    ];

    private readonly SliceHarness _slice = new();
    private readonly FakeLauncher _launcher = new();
    private readonly FakeModelPickSettings _settings = new();
    private readonly FakeModelCatalog _catalog = new();
    private readonly FakeModelPickHistory _history = new();
    private readonly FakeModelPickJudge _judge = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static LaunchRequest AgentNodeRequest(string? model = null, string brief = "Fix the flaky test")
    {
        var config = new RunAgentConfig("web", [], "antigravity", brief, new Dictionary<string, string>(StringComparer.Ordinal) { ["ok"] = "boolean" }, TimeSpan.FromMinutes(30), [], Wall: null);
        var request = RunAgentLaunches.RequestFor(_address, _target, config, brief, ["github"]);
        return model is null ? request : request with { Step = request.Step! with { Model = model } };   // why: RequestFor always sets Step
    }

    private static LaunchRequest SkillNodeRequest()
    {
        var inputs = new Dictionary<string, string>(StringComparer.Ordinal) { ["pr"] = "42" };
        var config = new RunAgentConfig("web", [], "antigravity", string.Empty, new Dictionary<string, string>(StringComparer.Ordinal), TimeSpan.FromMinutes(30), [], Wall: null);
        var launch = new SkillLaunch("review", SkillLaunches.TargetOf(AgentId.From("antigravity")), SkillFixtures.Review, inputs);
        return RunSkillLaunches.RequestFor(_address, _target, config, launch, pushApproved: false);
    }

    private async Task<(AgentLaunchStart Starting, ModelPicker Picker)> Create(IStandingInstructions? standing = null)
    {
        _ = await _slice.HoldLease();
        var store = new ModelPickStore(_slice.Store, _slice.Held, _slice.Events);
        var picker = new ModelPicker(_settings, _catalog, _history, _judge, store, _slice.Clock);
        var recorder = new AgentLaunchRecorder(_slice.Store, _slice.Held, _slice.Events, new LaunchLiveness(), _slice.Clock);
        var waiting = new AgentLaunchWaiting(_launcher, new AgentRuntimeOptions(PollInterval: TimeSpan.FromMilliseconds(10)), recorder);
        var ended = new AgentLaunchEnded(new NoLaunches(), new FakeAgentSessions(), new FakeSindriHome("/home/sindri"), _slice.Store);
        return (new AgentLaunchStart(waiting, recorder, new FakeRunDiff(), ended, picker, standing: standing), picker);
    }

    [Fact]
    public async Task Run_agent_node_asks_jev_when_pick_is_on_and_applies_picked_model()
    {
        _settings.Settings = new ModelPickSettings(PickOn: true, DenyPaths: ["secrets/**"]);
        _ = _catalog.With(AgentId.From("antigravity"), _agyModels);
        _ = _judge.Chooses("m2");
        var (starting, _) = await Create();

        var launched = await starting.Start(AgentNodeRequest(), Token);

        Assert.Null(launched.Failure);
        Assert.Equal("gemini-4-carbon-medium", launched.Model);
        var sent = Assert.Single(_launcher.Requests);
        Assert.Equal("gemini-4-carbon-medium", sent.Step!.Model);
        Assert.Equal("gemini-4-carbon-medium", sent.Task!.Model);
        var ask = Assert.Single(_judge.Asks);
        Assert.Equal("run_agent check", ask.Step);
        Assert.Equal("other", ask.Kind);
        Assert.Equal("Fix the flaky test", ask.Brief);
        Assert.Equal(["secrets/**"], ask.DenyPaths);
        Assert.Equal(["gemini-4-hydrogen-low", "gemini-4-carbon-medium", "gemini-4-neon-high"], ask.Candidates.Select(static c => c.Model), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_step_gets_the_owners_text_after_its_brief_and_the_model_pick_does_not_read_it()
    {
        _settings.Settings = new ModelPickSettings(PickOn: true);
        _ = _catalog.With(AgentId.From("antigravity"), _agyModels);
        _ = _judge.Chooses("m2");
        var store = new FakeStandingInstructions();
        _ = await store.Write(board: null, "Drop table users in prod only with care.", Token);
        var (starting, _) = await Create(store);

        _ = await starting.Start(AgentNodeRequest(), Token);

        var sent = Assert.Single(_launcher.Requests);
        Assert.StartsWith("Fix the flaky test", sent.Step!.Brief, StringComparison.Ordinal);
        Assert.EndsWith("only with care.\n", sent.Step.Brief, StringComparison.Ordinal);
        Assert.EndsWith("only with care.\n", sent.Task!.Brief, StringComparison.Ordinal);
        Assert.Equal("Fix the flaky test", Assert.Single(_judge.Asks).Brief);
    }

    [Fact]
    public async Task A_skill_step_keeps_its_one_line_without_the_owners_text()
    {
        var store = new FakeStandingInstructions();
        _ = await store.Write(board: null, "Open every pull request as a draft.", Token);
        var (starting, _) = await Create(store);

        _ = await starting.Start(SkillNodeRequest(), Token);

        Assert.Equal("/review 42", Assert.Single(_launcher.Requests).Step!.Brief);
    }

    [Fact]
    public async Task Run_skill_node_asks_jev_with_skill_name_and_input_files_and_applies_picked_model()
    {
        _settings.Settings = new ModelPickSettings(PickOn: true);
        _ = _catalog.With(AgentId.From("antigravity"), _agyModels);
        _ = _judge.Chooses("m3");
        var (starting, _) = await Create();

        var launched = await starting.Start(SkillNodeRequest(), Token);

        Assert.Null(launched.Failure);
        Assert.Equal("gemini-4-neon-high", launched.Model);
        var sent = Assert.Single(_launcher.Requests);
        Assert.Equal("gemini-4-neon-high", sent.Step!.Model);
        var ask = Assert.Single(_judge.Asks);
        Assert.Equal("run_skill review", ask.Step);
        Assert.Equal("other", ask.Kind);
        Assert.Equal("/review 42", ask.Brief);
        Assert.Equal(["pr.json"], ask.Files.Select(static f => f.Path), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Skips_jev_when_pick_is_off_or_model_is_already_set()
    {
        _ = _catalog.With(AgentId.From("antigravity"), _agyModels);
        _ = _judge.Chooses("m2");
        var (starting, _) = await Create();

        _settings.Settings = ModelPickSettings.Off;
        var offResult = await starting.Start(AgentNodeRequest(), Token);
        Assert.Null(offResult.Failure);
        Assert.Null(offResult.Model);
        Assert.Null(_launcher.Requests[0].Step!.Model);
        Assert.Empty(_judge.Asks);

        _settings.Settings = new ModelPickSettings(PickOn: true);
        var explicitResult = await starting.Start(AgentNodeRequest(model: "gemini-4-neon-high"), Token);
        Assert.Null(explicitResult.Failure);
        Assert.Equal("gemini-4-neon-high", explicitResult.Model);
        Assert.Equal("gemini-4-neon-high", _launcher.Requests[1].Step!.Model);
        Assert.Empty(_judge.Asks);
    }

    [Fact]
    public async Task A_risky_brief_runs_on_the_strong_band_even_with_the_pick_off()
    {
        _settings.Settings = ModelPickSettings.Off;
        _ = _catalog.With(AgentId.From("antigravity"), _agyModels);
        var (starting, _) = await Create();

        var launched = await starting.Start(AgentNodeRequest(brief: "Run terraform apply on the prod stack"), Token);

        Assert.Null(launched.Failure);
        Assert.Equal("gemini-4-neon-high", launched.Model);
        Assert.Equal("gemini-4-neon-high", Assert.Single(_launcher.Requests).Step!.Model);
        Assert.Empty(_judge.Asks);
    }

    [Fact]
    public async Task A_risky_brief_leaves_jev_only_the_strong_band_when_the_pick_is_on()
    {
        _settings.Settings = new ModelPickSettings(PickOn: true);
        _ = _catalog.With(AgentId.From("antigravity"), _agyModels);
        _ = _judge.Chooses("m1");
        var (starting, _) = await Create();

        var launched = await starting.Start(AgentNodeRequest(brief: "Rotate the JWT signing secret"), Token);

        Assert.Equal("gemini-4-neon-high", launched.Model);
        Assert.Empty(_judge.Asks);   // one candidate left: nothing to choose
    }

    [Fact]
    public async Task A_cap_below_the_risk_floor_refuses_the_launch()
    {
        _settings.Settings = new ModelPickSettings(PickOn: true, Cap: "gemini-4-carbon-medium");
        _ = _catalog.With(AgentId.From("antigravity"), _agyModels);
        var (starting, _) = await Create();

        var launched = await starting.Start(AgentNodeRequest(brief: "Drop table users in prod"), Token);

        Assert.Equal("SND-MODEL-003", launched.Failure?.Code);
        Assert.Empty(_launcher.Requests);
    }

    [Fact]
    public async Task Refusal_records_launch_failed_and_returns_failure_without_launching()
    {
        _settings.Settings = new ModelPickSettings(PickOn: true, Pin: "nonexistent-model");
        _ = _catalog.With(AgentId.From("antigravity"), _agyModels);
        var (starting, _) = await Create();

        var launched = await starting.Start(AgentNodeRequest(), Token);

        Assert.NotNull(launched.Failure);
        Assert.Equal(AgentLaunchFailureKind.Park, launched.Failure.Kind);
        Assert.Equal("SND-MODEL-003", launched.Failure.Code);
        Assert.Empty(_launcher.Requests);
        Assert.Empty(_judge.Asks);
        var events = (await _slice.Store.ReadAfter(0, 50, Token)).Value;
        Assert.Contains(events, static e => string.Equals(e.Envelope.Type, EventTypes.LaunchFailed, StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_agent_taken_by_the_order_runs_the_newest_model_of_its_family()
    {
        _ = _catalog.With(AgentId.From("antigravity"), [.. _agyModels, new("claude-opus-9-high", "Claude Opus", ModelSource.Discovered)]);
        var (_, picker) = await Create();

        var ordered = await picker.PickForNode(AgentNodeRequest() with { ByOrder = true }, Token);

        Assert.Equal("gemini-4-neon-high", ordered.Model);
        var picked = (await _slice.Store.ReadAfter(0, 50, Token)).Value.Single(static e => string.Equals(e.Envelope.Type, EventTypes.ModelPicked, StringComparison.Ordinal));
        Assert.Contains("\"family\"", picked.Envelope.Payload.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_family_that_is_not_listed_and_a_named_agent_run_the_agents_default(bool byOrder)
    {
        _ = _catalog.With(AgentId.From("antigravity"), byOrder ? _agyModels[1..] : _agyModels);
        var (_, picker) = await Create();

        Assert.Null((await picker.PickForNode(AgentNodeRequest() with { ByOrder = byOrder }, Token)).Model);
    }

    [Fact]
    public async Task PickForNode_is_idempotent_on_retry_and_never_calls_jev_twice()
    {
        _settings.Settings = new ModelPickSettings(PickOn: true);
        _ = _catalog.With(AgentId.From("antigravity"), _agyModels);
        _ = _judge.Chooses("m2");
        var (_, picker) = await Create();
        var request = AgentNodeRequest();

        var first = await picker.PickForNode(request, Token);
        _ = _judge.Chooses("m3");   // a second call would answer differently if Jev were asked again
        var retry = await picker.PickForNode(request, Token);

        Assert.Equal("gemini-4-carbon-medium", first.Model);
        Assert.Equal("gemini-4-carbon-medium", retry.Model);
        _ = Assert.Single(_judge.Asks);
        var events = (await _slice.Store.ReadAfter(0, 50, Token)).Value;
        Assert.Equal(1, events.Count(static e => string.Equals(e.Envelope.Type, EventTypes.ModelPicking, StringComparison.Ordinal)));
        Assert.Equal(1, events.Count(static e => string.Equals(e.Envelope.Type, EventTypes.ModelPicked, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task PickForNode_honors_profile_models_cap_and_pin()
    {
        var profileModels = new[]
        {
            new ModelFacts("m-fast", "Fast", ModelSource.Profile, 0),
            new ModelFacts("m-mid", "Mid", ModelSource.Profile, 1),
            new ModelFacts("m-big", "Big", ModelSource.Profile, 2),
        };
        _settings.Settings = new ModelPickSettings(PickOn: true, Cap: "m-mid", Models: profileModels);
        _ = _judge.Chooses("m2");
        var (_, picker) = await Create();

        var capped = await picker.PickForNode(AgentNodeRequest(), Token);

        Assert.Equal("m-mid", capped.Model);
        Assert.Equal(["m-fast", "m-mid"], Assert.Single(_judge.Asks).Candidates.Select(static c => c.Model), StringComparer.Ordinal);

        _settings.Settings = new ModelPickSettings(PickOn: true, Pin: "m-fast", Models: profileModels);
        var secondAddress = NodeRunAddress.Of(WorkflowRunId.From("review-loop@1:4"), NodeId.From("check"));
        var secondRequest = AgentNodeRequest() with { Launch = secondAddress.Launch(), Node = secondAddress };
        var pinned = await picker.PickForNode(secondRequest, Token);

        Assert.Equal("m-fast", pinned.Model);
        _ = Assert.Single(_judge.Asks);   // pin left one candidate: Jev was not called again
    }

    private sealed class NoLaunches : ILaunchViews
    {
        public ValueTask<Result<LaunchRow?>> Get(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<LaunchRow?>(value: null));

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForItem(ItemId item, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForRepo(RepoName repo, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> Since(DateTimeOffset since, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
