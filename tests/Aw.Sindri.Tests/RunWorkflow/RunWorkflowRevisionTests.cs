using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Graph.Validation;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.RunWorkflow;
using Aw.Sindri.Testing.Boards;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Graph;
using Microsoft.Extensions.Time.Testing;
using static Aw.Sindri.Tests.WorkflowWrites.WorkflowWriteRig;

namespace Aw.Sindri.Tests.RunWorkflow;

/// <summary>
/// 'sindri wf run --revision' (#3691): one real run of a saved revision that is not live. It must be a revision the workflow has and pass the activation checks; the live revision stays,
/// and a workflow with no live revision is refused like a plain run.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class RunWorkflowRevisionTests
{
    private const string NoTrigger = "{\"version\":1,\"name\":\"No trigger\",\"nodes\":[{\"id\":\"tell\",\"type\":\"notify\",\"config\":{\"title\":\"x\"}}],\"edges\":[]}";

    private readonly FakeTimeProvider _clock = new();
    private readonly InMemoryWorkflowStore _workflows;
    private readonly Starter _starter = new();
    private readonly SequentialIdGenerator _ids = new();
    private readonly AsyncLocalCallerContextAccessor _callers;
    private readonly RunWorkflowService _service;

    public RunWorkflowRevisionTests()
    {
        _workflows = new InMemoryWorkflowStore(_clock);
        _callers = new AsyncLocalCallerContextAccessor(_ids);
        _service = new RunWorkflowService(_workflows, new InMemoryWorkflowRunStore(_clock), _starter, new NoLaunches(), _callers, _clock, new FixtureChecker());
    }

    [Fact]
    public async Task A_saved_revision_runs_once_and_the_live_revision_stays()
    {
        await Live(SampleGraph());

        var result = await _service.Handle(new RunWorkflowRequest(Slug, Payload: null, "owner", Revision: 2), Token);

        Assert.True(result.IsSuccess);
        var started = Assert.Single(_starter.Requests);
        Assert.Equal(2, started.Revision);
        Assert.Equal(WorkflowRunId.Of(Slug, 2, started.Occurrence), result.Value.Run);
        Assert.Equal(1, (await _workflows.Get(Id, Token)).Value.ActiveRevision);
    }

    [Fact]
    public async Task No_revision_still_runs_the_live_one()
    {
        await Live(SampleGraph());

        _ = await _service.Handle(new RunWorkflowRequest(Slug, Payload: null, "owner"), Token);

        Assert.Equal(1, Assert.Single(_starter.Requests).Revision);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task A_revision_the_workflow_does_not_have_is_SND_GRAPH_008(int revision)
    {
        await Live(SampleGraph());

        var result = await _service.Handle(new RunWorkflowRequest(Slug, Payload: null, "owner", revision), Token);

        Assert.Equal(SindriErrors.GraphNotFound.Code, result.Error.Code);
        Assert.Empty(_starter.Requests);
    }

    [Fact]
    public async Task A_revision_that_fails_the_activation_checks_is_refused_like_activate()
    {
        await Live(GraphJson.Parse(NoTrigger).Value);

        var result = await _service.Handle(new RunWorkflowRequest(Slug, Payload: null, "owner", Revision: 2), Token);

        Assert.Equal(SindriErrors.GraphFindings.Code, result.Error.Code);
        Assert.Empty(_starter.Requests);
    }

    [Fact]
    public async Task A_workflow_that_was_never_live_is_refused_like_a_plain_run()
    {
        _ = (await _workflows.Create(Id, Slug, SampleGraph(), "owner", Token)).Value;

        var result = await _service.Handle(new RunWorkflowRequest(Slug, Payload: null, "owner", Revision: 1), Token);

        Assert.Equal(SindriErrors.GraphNotActive.Code, result.Error.Code);
        Assert.Empty(_starter.Requests);
    }

    [Fact]
    public async Task A_paused_workflow_is_refused_like_a_plain_run()
    {
        await Live(SampleGraph());
        _ = (await _workflows.Pause(Id, Token)).Value;

        var result = await _service.Handle(new RunWorkflowRequest(Slug, Payload: null, "owner", Revision: 2), Token);

        Assert.Equal(SindriErrors.GraphNotActive.Code, result.Error.Code);
        Assert.Empty(_starter.Requests);
    }

    [Fact]
    public async Task A_session_may_run_a_saved_revision_as_it_may_run_the_live_one()
    {
        await Live(SampleGraph());
        using var caller = _callers.Enter(new CallerContext(CallerClass.Session, Terminal: false, "session:s1", _ids.New<CommandId>(), _ids.New<CorrelationId>(), Repo: null));

        var result = await _service.Handle(new RunWorkflowRequest(Slug, Payload: null, "session:s1", Revision: 2), Token);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, Assert.Single(_starter.Requests).Revision);
    }

    [Fact]
    public async Task A_session_may_not_run_an_unactivated_revision_with_linear_move_state_but_the_owner_may()
    {
        var blocks = new Dictionary<string, IGraphBlockType>(GraphFixtures.Blocks, StringComparer.Ordinal)
        {
            [LinearMoveStateBlock.TypeName] = new LinearMoveStateBlock(new FakeLinearStatePort()),
        };
        var draftMove = GraphFixtures.Spec(
            [GraphFixtures.Trigger("daily"), new GraphNode(NodeId.From("move"), LinearMoveStateBlock.TypeName, Title: null, new System.Text.Json.Nodes.JsonObject { ["state"] = "In Review" })],
            [GraphFixtures.Edge("daily", "move")]);
        await Live(draftMove);
        var service = new RunWorkflowService(_workflows, new InMemoryWorkflowRunStore(_clock), _starter, new NoLaunches(), _callers, _clock, new CustomChecker(blocks));

        using (_callers.Enter(new CallerContext(CallerClass.Session, Terminal: false, "session:s1", _ids.New<CommandId>(), _ids.New<CorrelationId>(), Repo: null)))
        {
            var refused = await service.Handle(new RunWorkflowRequest(Slug, Payload: null, "session:s1", Revision: 2), Token);

            Assert.True(refused.IsError);
            Assert.Equal(SindriErrors.AuthRefused.Code, refused.Error.Code);
            Assert.Empty(_starter.Requests);
        }

        using (_callers.Enter(new CallerContext(CallerClass.Human, Terminal: true, "human:cli", _ids.New<CommandId>(), _ids.New<CorrelationId>(), Repo: null)))
        {
            var allowed = await service.Handle(new RunWorkflowRequest(Slug, Payload: null, "owner", Revision: 2), Token);

            Assert.True(allowed.IsSuccess);
            Assert.Equal(2, Assert.Single(_starter.Requests).Revision);
        }
    }

    [Fact]
    public async Task A_session_may_not_start_an_inactive_draft_revision_with_meta_gate_run_merge_while_the_human_may()
    {
        var blocks = new Dictionary<string, IGraphBlockType>(GraphFixtures.Blocks, StringComparer.Ordinal)
        {
            [MetaGateRunBlock.TypeName] = new MetaGateRunBlock(FakeMetaGatePort.NoTeam()),
        };
        var service = new RunWorkflowService(_workflows, new InMemoryWorkflowRunStore(_clock), _starter, new NoLaunches(), _callers, _clock, new CustomChecker(blocks));
        var mergeSpec = MetaGateSpec("merge");
        await Live(mergeSpec);

        using (_callers.Enter(new CallerContext(CallerClass.Session, Terminal: false, "session:s1", _ids.New<CommandId>(), _ids.New<CorrelationId>(), Repo: null)))
        {
            var refused = await service.Handle(new RunWorkflowRequest(Slug, Payload: null, "session:s1", Revision: 2), Token);

            Assert.True(refused.IsError);
            Assert.Equal(SindriErrors.AuthRefused.Code, refused.Error.Code);
            Assert.Empty(_starter.Requests);
        }

        using (_callers.Enter(new CallerContext(CallerClass.Human, Terminal: true, "human:cli", _ids.New<CommandId>(), _ids.New<CorrelationId>(), Repo: null)))
        {
            var human = await service.Handle(new RunWorkflowRequest(Slug, Payload: null, "human:cli", Revision: 2), Token);
            Assert.True(human.IsSuccess);
            Assert.Equal(2, Assert.Single(_starter.Requests).Revision);
        }

        _ = (await _workflows.Activate(Id, 2, Token)).Value;
        using (_callers.Enter(new CallerContext(CallerClass.Session, Terminal: false, "session:s1", _ids.New<CommandId>(), _ids.New<CorrelationId>(), Repo: null)))
        {
            var active = await service.Handle(new RunWorkflowRequest(Slug, Payload: null, "session:s1", Revision: 2), Token);
            Assert.True(active.IsSuccess);
            Assert.Equal(2, _starter.Requests.Count);
        }
    }

    private static GraphSpec MetaGateSpec(string action) => new(Version: 1, Name: "Gate", Description: null, Concurrency: null, Resources: null,
        Nodes:
        [
            GraphFixtures.Trigger("start"),
            new GraphNode(NodeId.From("gate"), MetaGateRunBlock.TypeName, Title: null, new System.Text.Json.Nodes.JsonObject { ["repo"] = "web", ["pr"] = 42, ["action"] = action }),
        ],
        Edges: [new GraphEdge(NodeId.From("start"), Output: null, NodeId.From("gate"))]);

    private sealed class CustomChecker(IReadOnlyDictionary<string, IGraphBlockType> blocks) : IWorkflowChecker
    {
        public ValueTask<GraphValidator> Validator(CancellationToken cancellationToken) =>
            ValueTask.FromResult(GraphFixtures.Validator(blocks: blocks));
    }
    // Revision 1 is live; revision 2 (the given spec) is saved and not live.
    private async Task Live(GraphSpec second)
    {
        _ = (await _workflows.Create(Id, Slug, SampleGraph(), "owner", Token)).Value;
        _ = (await _workflows.Activate(Id, 1, Token)).Value;
        _ = (await _workflows.Save(Id, 1, second, "owner", Token)).Value;
    }

    private sealed class Starter : IGraphRunStarter
    {
        public List<GraphStartRequest> Requests { get; } = [];

        public ValueTask<Result<GraphStart>> Start(GraphStartRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return ValueTask.FromResult<Result<GraphStart>>(new GraphStart(GraphStartKind.Started, WorkflowRunId.Of(request.Slug, request.Revision, request.Occurrence)));
        }
    }

    private sealed class NoLaunches : IGraphLaunchRuns
    {
        public ValueTask<Result<WorkflowRunId?>> RunOf(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult<Result<WorkflowRunId?>>((WorkflowRunId?)null);
    }
}
