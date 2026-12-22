using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.RerunWorkflowRun;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.RerunWorkflowRun;

/// <summary>
/// Who may re-run a test run (#5218): a re-run keeps the test options, so a session may not re-run a test that ran the model or agents (owner usage, as in the test route).
/// The graph is t -> b; every re-run starts from b.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class RerunTestCallerTests
{
    private const string Fenced = "{\"withModel\":false,\"withAgents\":false}";
    private const string WithModel = "{\"withModel\":true,\"withAgents\":false}";
    private const string WithAgents = "{\"withModel\":false,\"withAgents\":true}";

    private static readonly WorkflowId _id = WorkflowId.From("WF-00000000000000000000000000000001");
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("nightly-check");
    private static readonly WorkflowRunId _source = WorkflowRunId.Of(_slug, 1, 1);

    private readonly FakeTimeProvider _clock = new();
    private readonly SequentialIdGenerator _ids = new();
    private readonly InMemoryWorkflowStore _workflows;
    private readonly InMemoryWorkflowRunStore _runs;
    private readonly CountingStarter _starter = new();

    public RerunTestCallerTests()
    {
        _workflows = new InMemoryWorkflowStore(_clock);
        _runs = new InMemoryWorkflowRunStore(_clock);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(WithModel)]
    [InlineData(WithAgents)]
    public async Task A_session_may_not_rerun_a_test_with_the_model_or_agents(string options)
    {
        await EndedTest(options);

        var result = await Rerun(CallerClass.Session);

        Assert.True(result.IsError);
        Assert.Equal(SindriErrors.AuthRefused.Code, result.Error.Code);
        Assert.Equal(0, _starter.Started);
    }

    [Fact]
    public async Task A_session_may_rerun_a_fenced_test()
    {
        await EndedTest(Fenced);

        var result = await Rerun(CallerClass.Session);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, _starter.Started);
    }

    [Fact]
    public async Task The_owner_may_rerun_a_test_with_agents()
    {
        await EndedTest(WithAgents);

        var result = await Rerun(CallerClass.Human);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, _starter.Started);
    }

    [Fact]
    public async Task Mate_may_rerun_agent_tests_without_auth_or_launch_404_while_regular_launched_session_gets_SND_AUTH_002()
    {
        await EndedTest(WithAgents);
        var failingLaunches = new FailingLaunches(SindriErrors.LaunchNotFound.With("no ledger row for launch"));

        var mateCallers = new FixedCallerContextAccessor(A.Caller().Mate().Build());
        var fromMate = await new RerunWorkflowRunService(_workflows, _runs, _starter, mateCallers, skills: null, failingLaunches)
            .Handle(new RerunWorkflowRunRequest(_source, "b", Input: null, "human:mate"), Token);
        Assert.True(fromMate.IsSuccess);

        var defenseMateCallers = new FixedCallerContextAccessor(A.Caller().Launched().Build() with { IsMate = true });
        var fromDefenseMate = await new RerunWorkflowRunService(_workflows, _runs, _starter, defenseMateCallers, skills: null, failingLaunches)
            .Handle(new RerunWorkflowRunRequest(_source, "b", Input: null, "human:mate"), Token);
        Assert.True(fromDefenseMate.IsSuccess);
        Assert.Equal(2, _starter.Started);

        var regularStepCallers = new FixedCallerContextAccessor(A.Caller().Launched().Build());
        var refused = await new RerunWorkflowRunService(_workflows, _runs, _starter, regularStepCallers)
            .Handle(new RerunWorkflowRunRequest(_source, "b", Input: null, "session:launch"), Token);
        Assert.True(refused.IsError);
        Assert.Equal(SindriErrors.AuthRefused.Code, refused.Error.Code);
        Assert.Equal(2, _starter.Started);
    }

    private sealed class FailingLaunches(Error error) : IGraphLaunchRuns
    {
        public ValueTask<Result<WorkflowRunId?>> RunOf(Core.Launch.LaunchId launch, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<WorkflowRunId?>>(error);
    }

    [Fact]
    public async Task A_session_may_not_rerun_a_live_run_on_an_unactivated_revision_with_linear_move_state_but_the_owner_may()
    {
        var (t, b) = (NodeId.From("t"), NodeId.From("b"));
        var rev1 = new GraphSpec(Version: 1, Name: "Move", Description: null, Concurrency: null, Resources: null,
            Nodes: [new GraphNode(t, "manual", Title: null, [])], Edges: []);
        var rev2 = new GraphSpec(Version: 1, Name: "Move", Description: null, Concurrency: null, Resources: null,
            Nodes: [new GraphNode(t, "manual", Title: null, []), new GraphNode(b, "linear_move_state", Title: null, new System.Text.Json.Nodes.JsonObject { ["state"] = "In Review" })],
            Edges: [new GraphEdge(t, Output: null, b)]);
        _ = (await _workflows.Create(_id, _slug, rev1, "owner", Token)).Value;
        _ = (await _workflows.Activate(_id, 1, Token)).Value;
        _ = (await _workflows.Save(_id, 1, rev2, "owner", Token)).Value;
        var draftRun = WorkflowRunId.Of(_slug, 2, 1);
        var now = _clock.GetUtcNow();
        _ = (await _runs.Insert(new WorkflowRun(draftRun, _id, 2, "{\"kind\":\"manual\"}", WorkflowRunStatus.Failed, Outputs: null, Error: "err", ItemId: null, now, now, Mode: WorkflowRunMode.Live), Token)).Value;
        _ = (await _runs.RecordNodeRun(new NodeRun(draftRun, t, 0, NodeRunStatus.Succeeded, Input: "{}", "{}", Truncated: false, Error: null, Usage: null), Token)).Value;
        _ = (await _runs.RecordNodeRun(new NodeRun(draftRun, b, 0, NodeRunStatus.Failed, Input: "{}", Output: null, Truncated: false, Error: "err", Usage: null), Token)).Value;

        var sessionCallers = new FixedCallerContextAccessor(new CallerContext(CallerClass.Session, Terminal: false, "session:s1", _ids.New<CommandId>(), _ids.New<CorrelationId>(), Repo: null));
        var refused = await new RerunWorkflowRunService(_workflows, _runs, _starter, sessionCallers).Handle(new RerunWorkflowRunRequest(draftRun, "b", Input: null, "session:s1"), Token);

        Assert.True(refused.IsError);
        Assert.Equal(SindriErrors.AuthRefused.Code, refused.Error.Code);
        Assert.Equal(0, _starter.Started);

        var humanCallers = new FixedCallerContextAccessor(new CallerContext(CallerClass.Human, Terminal: true, "human:cli", _ids.New<CommandId>(), _ids.New<CorrelationId>(), Repo: null));
        var allowed = await new RerunWorkflowRunService(_workflows, _runs, _starter, humanCallers).Handle(new RerunWorkflowRunRequest(draftRun, "b", Input: null, "owner"), Token);

        Assert.True(allowed.IsSuccess);
        Assert.Equal(1, _starter.Started);
    }

    [Fact]
    public async Task A_session_may_not_rerun_an_inactive_draft_revision_with_meta_gate_run_merge_while_the_human_may()
    {
        var (t, b) = (NodeId.From("t"), NodeId.From("b"));
        var activeSpec = new GraphSpec(Version: 1, Name: "Gate", Description: null, Concurrency: null, Resources: null,
            Nodes: [new GraphNode(t, "manual", Title: null, []), new GraphNode(b, Core.Graph.Blocks.MetaGateRunBlock.TypeName, Title: null, new System.Text.Json.Nodes.JsonObject { ["repo"] = "web", ["pr"] = 42, ["action"] = "check" })],
            Edges: [new GraphEdge(t, Output: null, b)]);
        var draftMergeSpec = new GraphSpec(Version: 1, Name: "Gate", Description: null, Concurrency: null, Resources: null,
            Nodes: [new GraphNode(t, "manual", Title: null, []), new GraphNode(b, Core.Graph.Blocks.MetaGateRunBlock.TypeName, Title: null, new System.Text.Json.Nodes.JsonObject { ["repo"] = "web", ["pr"] = 42, ["action"] = "merge" })],
            Edges: [new GraphEdge(t, Output: null, b)]);
        _ = (await _workflows.Create(_id, _slug, activeSpec, "owner", Token)).Value;
        _ = (await _workflows.Activate(_id, 1, Token)).Value;
        _ = (await _workflows.Save(_id, 1, draftMergeSpec, "owner", Token)).Value;
        var draftRun = WorkflowRunId.Of(_slug, 2, 1);
        var now = _clock.GetUtcNow();
        _ = (await _runs.Insert(new WorkflowRun(draftRun, _id, 2, "{\"kind\":\"manual\"}", WorkflowRunStatus.Succeeded, Outputs: null, Error: null, ItemId: null, now, now, Mode: WorkflowRunMode.Live), Token)).Value;
        foreach (var node in new[] { t, b })
        {
            _ = (await _runs.RecordNodeRun(new NodeRun(draftRun, node, 0, NodeRunStatus.Succeeded, Input: "{}", "{\"outcome\":\"passed\"}", Truncated: false, Error: null, Usage: null), Token)).Value;
        }

        var sessionCallers = new FixedCallerContextAccessor(new CallerContext(CallerClass.Session, Terminal: false, "session:s1", _ids.New<CommandId>(), _ids.New<CorrelationId>(), Repo: null));
        var refused = await new RerunWorkflowRunService(_workflows, _runs, _starter, sessionCallers).Handle(new RerunWorkflowRunRequest(draftRun, "b", Input: null, "session:s1"), Token);

        Assert.True(refused.IsError);
        Assert.Equal(SindriErrors.AuthRefused.Code, refused.Error.Code);
        Assert.Equal(0, _starter.Started);

        var humanCallers = new FixedCallerContextAccessor(new CallerContext(CallerClass.Human, Terminal: true, "human:cli", _ids.New<CommandId>(), _ids.New<CorrelationId>(), Repo: null));
        var allowed = await new RerunWorkflowRunService(_workflows, _runs, _starter, humanCallers).Handle(new RerunWorkflowRunRequest(draftRun, "b", Input: null, "human:cli"), Token);

        Assert.True(allowed.IsSuccess);
        Assert.Equal(1, _starter.Started);
    }

    private ValueTask<Result<RerunWorkflowRunResponse>> Rerun(CallerClass caller)
    {
        var callers = new FixedCallerContextAccessor(new CallerContext(caller, Terminal: false, "caller", _ids.New<CommandId>(), _ids.New<CorrelationId>(), Repo: null));
        return new RerunWorkflowRunService(_workflows, _runs, _starter, callers).Handle(new RerunWorkflowRunRequest(_source, "b", Input: null, "caller"), Token);
    }

    // A succeeded test run of revision 1 with the given options.
    private async Task EndedTest(string options)
    {
        var (t, b) = (NodeId.From("t"), NodeId.From("b"));
        var spec = new GraphSpec(Version: 1, Name: "Nightly check", Description: null, Concurrency: null, Resources: null,
            Nodes: [new GraphNode(t, "manual", Title: null, []), new GraphNode(b, "http", Title: null, [])],
            Edges: [new GraphEdge(t, Output: null, b)]);
        _ = (await _workflows.Create(_id, _slug, spec, "owner", Token)).Value;
        _ = (await _workflows.Activate(_id, 1, Token)).Value;
        var now = _clock.GetUtcNow();
        _ = (await _runs.Insert(new WorkflowRun(_source, _id, 1, "{\"kind\":\"manual\"}", WorkflowRunStatus.Succeeded, Outputs: null, Error: null, ItemId: null, now, now,
            Mode: WorkflowRunMode.Test, TestOptions: options), Token)).Value;
        foreach (var node in new[] { t, b })
        {
            _ = (await _runs.RecordNodeRun(new NodeRun(_source, node, 0, NodeRunStatus.Succeeded, Input: "{}", "{\"n\":1}", Truncated: false, Error: null, Usage: null), Token)).Value;
        }
    }

    /// <summary>Counts the starts it is asked for.</summary>
    private sealed class CountingStarter : IGraphRunStarter
    {
        public int Started { get; private set; }

        public ValueTask<Result<GraphStart>> Start(GraphStartRequest request, CancellationToken cancellationToken)
        {
            Started++;
            return ValueTask.FromResult<Result<GraphStart>>(new GraphStart(GraphStartKind.Started, WorkflowRunId.Of(request.Slug, request.Revision, request.Occurrence)));
        }
    }
}
