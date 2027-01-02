using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Judge;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.Workflow;

/// <summary>A model a 'run_agent' step names stays inside the limits a pick has (issue 5696): the strong floor of a risky brief, the profile's cap and its pin. Outside them the step parks and says which one.</summary>
[Lane(TestLane.Unit)]
public sealed class NamedStepModelTests
{
    private const string Cheap = "gemini-4-hydrogen-low";
    private const string Middle = "gemini-4-carbon-medium";
    private const string Strong = "gemini-4-neon-high";
    private const string Calm = "Fix the flaky test";
    private const string Risky = "Run terraform destroy on the staging stack";

    private static readonly AgentId _agent = AgentId.From("antigravity");
    private static readonly NodeRunAddress _address = NodeRunAddress.Of(WorkflowRunId.From("review-loop@1:3"), NodeId.From("check"));

    private readonly SliceHarness _slice = new();
    private readonly FakeLauncher _launcher = new();
    private readonly FakeModelPickJudge _judge = new();
    private readonly FakeModelCatalog _catalog = new FakeModelCatalog().With(_agent, new ModelFacts(Cheap, "Cheap", ModelSource.Discovered), new ModelFacts(Middle, "Middle", ModelSource.Discovered), new ModelFacts(Strong, "Strong", ModelSource.Discovered));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<AgentLaunched> Start(string model, string brief, ModelPickSettings settings,
        FakeModelCatalog? catalog = null, bool preferred = false)
    {
        _ = await _slice.HoldLease();
        var config = new RunAgentConfig("web", [], _agent.Value, brief, new Dictionary<string, string>(StringComparer.Ordinal), TimeSpan.FromMinutes(30), [], Wall: null) { Model = model };
        var target = new AgentStepTarget(A.FirstItemId, _agent, "/work/web", RepoName.From("web"));
        var request = RunAgentLaunches.RequestFor(_address, target, config, brief, []) with { ModelPreferred = preferred };
        var picker = new ModelPicker(new FakeModelPickSettings { Settings = settings }, catalog ?? _catalog, new FakeModelPickHistory(), _judge, new ModelPickStore(_slice.Store, _slice.Held, _slice.Events), _slice.Clock);
        var recorder = new AgentLaunchRecorder(_slice.Store, _slice.Held, _slice.Events, new LaunchLiveness(), _slice.Clock);
        var starting = new AgentLaunchStart(
            new AgentLaunchWaiting(_launcher, new AgentRuntimeOptions(PollInterval: TimeSpan.FromMilliseconds(10)), recorder),
            recorder, new FakeRunDiff(), new AgentLaunchEnded(new NoLaunches(), new FakeAgentSessions(), new FakeSindriHome("/home/sindri"), _slice.Store), picker);
        return await starting.Start(request, Token);
    }

    public static TheoryData<string, string, bool, string?, string?> Allowed => new()
    {
        { "a-model-of-another-computer", Calm, false, null, null },
        { "a-model-of-another-computer", Calm, true, null, null },
        { Strong, Risky, false, null, null },
        { Cheap, Calm, true, Middle, null },
        { Middle, Calm, true, Middle, null },
        { Middle, Calm, true, null, Middle },
        { "only-the-pin-knows-it", Calm, true, null, "only-the-pin-knows-it" },
    };

    [Theory]
    [MemberData(nameof(Allowed))]
    public async Task A_named_model_inside_the_limits_runs_and_nobody_is_asked(string model, string brief, bool pickOn, string? cap, string? pin)
    {
        var launched = await Start(model, brief, new ModelPickSettings(pickOn, pin, cap));

        Assert.Null(launched.Failure);
        Assert.Equal(model, launched.Model);
        var sent = Assert.Single(_launcher.Requests);
        Assert.Equal((model, model), (sent.Step!.Model, sent.Task!.Model));
        Assert.Empty(_judge.Asks);
    }

    public static TheoryData<string, string, bool, string?, string?, string> Refused => new()
    {
        { Cheap, Risky, false, null, null, "strong model" },
        { Cheap, Risky, true, null, null, "strong model" },
        { "a-model-of-another-computer", Risky, false, null, null, "strong model" },
        { Strong, Calm, true, Middle, null, "workflow.agent.cap" },
        { "a-model-of-another-computer", Calm, true, Middle, null, "workflow.agent.cap" },
        { Strong, Calm, true, null, Middle, "workflow.agent.pin" },
        { Middle, Risky, true, null, Middle, "strong model" },
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public async Task A_named_model_outside_a_limit_parks_the_step_and_names_the_limit(string model, string brief, bool pickOn, string? cap, string? pin, string limit)
    {
        var launched = await Start(model, brief, new ModelPickSettings(pickOn, pin, cap));

        var failure = Assert.IsType<AgentLaunchFailure>(launched.Failure);
        Assert.Equal((AgentLaunchFailureKind.Park, "SND-MODEL-003"), (failure.Kind, failure.Code));
        Assert.Contains(model, failure.Message, StringComparison.Ordinal);
        Assert.Contains(limit, failure.Message, StringComparison.Ordinal);
        Assert.Empty(_launcher.Requests);
        Assert.Empty(_judge.Asks);
    }

    [Theory]
    [InlineData(Middle, null, Middle)]
    [InlineData(Strong, null, Middle)]
    [InlineData(Cheap, Middle, null)]
    public async Task Limits_that_no_model_meets_together_are_all_named_and_no_model_is_offered(string model, string? cap, string? pin)
    {
        var launched = await Start(model, Risky, new ModelPickSettings(PickOn: true, pin, cap));

        var message = Assert.IsType<AgentLaunchFailure>(launched.Failure).Message;
        Assert.Contains("strong model", message, StringComparison.Ordinal);
        Assert.Contains(cap is null ? "workflow.agent.pin" : "workflow.agent.cap", message, StringComparison.Ordinal);
        Assert.Contains("no model that antigravity lists meets the limits", message, StringComparison.Ordinal);
        Assert.DoesNotContain("name one of these", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unlisted_model_under_a_limit_is_refused_with_the_models_that_meet_it()
    {
        var launched = await Start("a-model-of-another-computer", Risky, ModelPickSettings.Off);

        var message = Assert.IsType<AgentLaunchFailure>(launched.Failure).Message;
        Assert.Contains("doesn't list 'a-model-of-another-computer'", message, StringComparison.Ordinal);
        Assert.Contains("name one of these: " + Strong, message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_agent_that_lists_no_models_cannot_show_that_a_named_one_is_strong()
    {
        var launched = await Start(Strong, Risky, ModelPickSettings.Off, new FakeModelCatalog());

        Assert.Equal("SND-MODEL-003", launched.Failure?.Code);
        Assert.Empty(_launcher.Requests);
    }

    [Fact]
    public async Task A_risk_floor_replaces_a_model_a_person_picked_for_a_running_step()
    {
        var started = await Start(Cheap, Risky, ModelPickSettings.Off, preferred: true);

        Assert.Null(started.Failure);
        Assert.Equal(Strong, Assert.Single(_launcher.Requests).Step?.Model);
    }

    [Fact]
    public async Task The_launch_records_that_the_step_named_its_model()
    {
        _ = await Start(Middle, Calm, ModelPickSettings.Off);

        var events = (await _slice.Store.ReadAfter(0, 50, Token)).Value;
        _ = Assert.Single(events, static e => string.Equals(e.Envelope.Type, EventTypes.ModelPicked, StringComparison.Ordinal));
    }

    private sealed class NoLaunches : ILaunchViews
    {
        public ValueTask<Result<LaunchRow?>> Get(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<LaunchRow?>(value: null));

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForItem(ItemId item, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForRepo(RepoName repo, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> Since(DateTimeOffset since, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
