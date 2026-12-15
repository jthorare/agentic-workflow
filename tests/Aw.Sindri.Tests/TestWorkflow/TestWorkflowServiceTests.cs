using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.TestWorkflow;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.RunWorkflow;
using Microsoft.Extensions.Time.Testing;
using static Aw.Sindri.Tests.WorkflowWrites.WorkflowWriteRig;

namespace Aw.Sindri.Tests.TestWorkflow;

/// <summary>
/// POST /sindri/workflows/{slug}/test (Workflows page spec §3.2, §5, §8; #3198): a test run of the newest saved revision, after validate, in the test number band,
/// with a person's or an agent's options kept on the run row. A session may not turn on the model or agents (owner usage).
/// </summary>
[Lane(TestLane.Unit)]
public sealed class TestWorkflowServiceTests
{
    private const string NoTrigger = "{\"version\":1,\"name\":\"No trigger\",\"nodes\":[{\"id\":\"tell\",\"type\":\"notify\",\"config\":{\"title\":\"x\"}}],\"edges\":[]}";

    private readonly FakeTimeProvider _clock = new();
    private readonly InMemoryWorkflowStore _workflows;
    private readonly InMemoryWorkflowRunStore _runs;
    private readonly Starter _starter;
    private readonly SequentialIdGenerator _ids = new();
    private readonly AsyncLocalCallerContextAccessor _callers;
    private readonly TestWorkflowService _service;

    public TestWorkflowServiceTests()
    {
        _workflows = new InMemoryWorkflowStore(_clock);
        _runs = new InMemoryWorkflowRunStore(_clock);
        _starter = new Starter(_runs, _clock);
        _callers = new AsyncLocalCallerContextAccessor(_ids);
        _service = new TestWorkflowService(_workflows, _runs, _starter, new FixtureChecker(), _callers, _clock);
    }

    [Fact]
    public async Task A_test_starts_the_newest_revision_in_test_mode_and_answers_the_run()
    {
        await Live(SampleGraph());

        var result = await _service.Handle(Request(), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        var started = Assert.Single(_starter.Requests);
        Assert.Equal(2, started.Revision);
        Assert.Equal(WorkflowRunMode.Test, started.Mode);
        Assert.Equal(WorkflowRunNumbers.TestFirst, started.Occurrence);
        Assert.Equal(WorkflowRunId.Of(Slug, 2, WorkflowRunNumbers.TestFirst), result.Value.Run);
        Assert.Equal(Slug, result.Value.Slug);
        Assert.Equal(2, result.Value.Revision);
        Assert.Equal(WorkflowRunMode.Test, result.Value.Mode);
        Assert.Equal(1, (await _workflows.Get(Id, Token)).Value.ActiveRevision);
    }

    [Fact]
    public async Task A_named_revision_is_the_one_tested()
    {
        await Live(SampleGraph());

        _ = await _service.Handle(Request() with { Revision = 1 }, Token);

        Assert.Equal(1, Assert.Single(_starter.Requests).Revision);
    }

    [Fact]
    public async Task A_workflow_that_was_never_activated_can_be_tested()
    {
        _ = (await _workflows.Create(Id, Slug, SampleGraph(), "owner", Token)).Value;

        var result = await _service.Handle(Request(), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal(1, Assert.Single(_starter.Requests).Revision);
    }

    [Fact]
    public async Task A_paused_workflow_can_be_tested()
    {
        await Live(SampleGraph());
        _ = (await _workflows.Pause(Id, Token)).Value;

        var result = await _service.Handle(Request(), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
    }

    [Fact]
    public async Task A_revision_that_fails_validate_is_refused_with_its_findings_and_nothing_starts()
    {
        await Live(GraphJson.Parse(NoTrigger).Value);

        var result = await _service.Handle(Request(), Token);

        Assert.Equal(SindriErrors.GraphFindings.Code, result.Error.Code);
        Assert.Empty(_starter.Requests);
    }

    [Fact]
    public async Task An_unknown_workflow_is_SND_GRAPH_008()
    {
        var result = await _service.Handle(Request(), Token);

        Assert.Equal(SindriErrors.GraphNotFound.Code, result.Error.Code);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task A_revision_the_workflow_does_not_have_is_SND_GRAPH_008(int revision)
    {
        await Live(SampleGraph());

        var result = await _service.Handle(Request() with { Revision = revision }, Token);

        Assert.Equal(SindriErrors.GraphNotFound.Code, result.Error.Code);
        Assert.Empty(_starter.Requests);
    }

    [Fact]
    public async Task The_trigger_payload_is_the_one_given_and_without_one_it_is_empty()
    {
        await Live(SampleGraph());

        _ = await _service.Handle(Request() with { Trigger = "{\"pr\":7}" }, Token);
        _ = await _service.Handle(Request(), Token);

        var given = JsonNode.Parse(_starter.Requests[0].Trigger)!;
        var empty = JsonNode.Parse(_starter.Requests[1].Trigger)!;
        Assert.Equal("manual", given["kind"]!.GetValue<string>());
        Assert.Equal(7, given["payload"]!["pr"]!.GetValue<int>());
        Assert.Null(empty["payload"]);
    }

    [Fact]
    public async Task A_trigger_that_is_not_a_json_object_is_SND_GRAPH_106()
    {
        await Live(SampleGraph());

        var result = await _service.Handle(Request() with { Trigger = "[1]" }, Token);

        Assert.Equal(SindriErrors.GraphBadPayload.Code, result.Error.Code);
        Assert.Empty(_starter.Requests);
    }

    [Fact]
    public async Task A_second_test_takes_the_next_number_of_the_test_band_and_never_a_live_number()
    {
        await Live(SampleGraph());

        _ = await _service.Handle(Request(), Token);
        var second = await _service.Handle(Request(), Token);

        Assert.Equal(WorkflowRunId.Of(Slug, 2, WorkflowRunNumbers.TestFirst + 1), second.Value.Run);
    }

    [Fact]
    public async Task The_options_a_person_chose_are_kept_on_the_run()
    {
        await Live(SampleGraph());

        _ = await _service.Handle(Request() with { WithModel = true, WithAgents = true }, Token);

        var options = JsonNode.Parse(Assert.Single(_starter.Requests).TestOptions!)!;
        Assert.True(options["withModel"]!.GetValue<bool>());
        Assert.True(options["withAgents"]!.GetValue<bool>());
    }

    [Fact]
    public async Task A_fenced_test_keeps_both_options_off()
    {
        await Live(SampleGraph());

        _ = await _service.Handle(Request(), Token);

        var options = JsonNode.Parse(Assert.Single(_starter.Requests).TestOptions!)!;
        Assert.False(options["withModel"]!.GetValue<bool>());
        Assert.False(options["withAgents"]!.GetValue<bool>());
    }

    [Fact]
    public async Task A_session_may_run_a_fenced_test()
    {
        await Live(SampleGraph());
        using var caller = Session();

        var result = await _service.Handle(Request(), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
    }

    [Fact]
    public async Task A_session_may_not_turn_on_agents()
    {
        await Live(SampleGraph());
        using var caller = Session();

        var result = await _service.Handle(Request() with { WithAgents = true }, Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, result.Error.Code);
        Assert.Empty(_starter.Requests);
    }

    [Fact]
    public async Task A_session_may_not_turn_on_the_model()
    {
        await Live(SampleGraph());
        using var caller = Session();

        var result = await _service.Handle(Request() with { WithModel = true }, Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, result.Error.Code);
        Assert.Empty(_starter.Requests);
    }

    [Fact]
    public async Task Picking_a_real_event_is_not_built_yet()
    {
        await Live(SampleGraph());

        var result = await _service.Handle(Request() with { TriggerEvent = "evt-1" }, Token);

        Assert.Equal(SindriErrors.GraphNotBuilt.Code, result.Error.Code);
        Assert.Empty(_starter.Requests);
    }

    [Fact]
    public async Task Pins_are_not_built_yet()
    {
        await Live(SampleGraph());

        var result = await _service.Handle(Request() with { Pins = [new TestPin("a", "{}")] }, Token);

        Assert.Equal(SindriErrors.GraphNotBuilt.Code, result.Error.Code);
        Assert.Empty(_starter.Requests);
    }

    private static TestWorkflowRequest Request() => new(Slug, Revision: null, Trigger: null, TriggerEvent: null, Pins: null, WithModel: false, WithAgents: false, "owner");

    private IDisposable Session() =>
        _callers.Enter(new CallerContext(CallerClass.Session, Terminal: false, "session:s1", _ids.New<CommandId>(), _ids.New<CorrelationId>(), Repo: null));

    // Revision 1 is live; revision 2 (the given spec) is saved and not live.
    private async Task Live(GraphSpec second)
    {
        _ = (await _workflows.Create(Id, Slug, SampleGraph(), "owner", Token)).Value;
        _ = (await _workflows.Activate(Id, 1, Token)).Value;
        _ = (await _workflows.Save(Id, 1, second, "owner", Token)).Value;
    }

    // Records the request and the run row the way GraphRunStarter does, so the next test number moves.
    private sealed class Starter(InMemoryWorkflowRunStore runs, TimeProvider clock) : IGraphRunStarter
    {
        public List<GraphStartRequest> Requests { get; } = [];

        public async ValueTask<Result<GraphStart>> Start(GraphStartRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            var id = WorkflowRunId.Of(request.Slug, request.Revision, request.Occurrence);
            var run = new WorkflowRun(id, request.Workflow, request.Revision, request.Trigger, WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, clock.GetUtcNow(), EndedAt: null, request.Mode, request.TestOptions);
            var inserted = await runs.Insert(run, cancellationToken);
            return inserted.IsError ? inserted.Error : new GraphStart(GraphStartKind.Started, id);
        }
    }
}
