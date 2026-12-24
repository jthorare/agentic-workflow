using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Features.RerunWorkflowRun;
using Aw.Sindri.Testing.Workflow;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.RerunWorkflowRun;

/// <summary>
/// A re-run keeps the source run's mode (#5218): re-running a test run starts a test run with the same test options, and a live run's re-run stays live.
/// The graph is t -> a -> b; every re-run starts from b.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class RerunTestModeTests
{
    private const string Options = "{\"withModel\":false,\"withAgents\":false,\"pinned\":[\"a\"]}";

    private static readonly WorkflowId _id = WorkflowId.From("WF-00000000000000000000000000000001");
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("nightly-check");
    private static readonly WorkflowRunId _source = WorkflowRunId.Of(_slug, 1, 1);

    private readonly FakeTimeProvider _clock = new();
    private readonly InMemoryWorkflowStore _workflows;
    private readonly InMemoryWorkflowRunStore _runs;
    private readonly RecordingStarter _starter;
    private readonly RerunWorkflowRunService _service;

    public RerunTestModeTests()
    {
        _workflows = new InMemoryWorkflowStore(_clock);
        _runs = new InMemoryWorkflowRunStore(_clock);
        _starter = new RecordingStarter(_runs, _clock);
        _service = new RerunWorkflowRunService(_workflows, _runs, _starter);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static NodeId N(string id) => NodeId.From(id);

    [Fact]
    public async Task A_rerun_of_a_test_run_starts_a_test_run()
    {
        await EndedRun(WorkflowRunMode.Test, Options);

        var result = await _service.Handle(new RerunWorkflowRunRequest(_source, "b", Input: null, "owner"), Token);

        Assert.True(result.IsSuccess);
        Assert.Equal(WorkflowRunMode.Test, Assert.Single(_starter.Requests).Mode);
    }

    [Fact]
    public async Task A_rerun_of_a_test_run_keeps_its_test_options()
    {
        await EndedRun(WorkflowRunMode.Test, Options);

        var result = await _service.Handle(new RerunWorkflowRunRequest(_source, "b", Input: null, "owner"), Token);

        Assert.True(result.IsSuccess);
        Assert.Equal(Options, Assert.Single(_starter.Requests).TestOptions);
    }

    [Fact]
    public async Task A_rerun_of_a_live_run_stays_live()
    {
        await EndedRun(WorkflowRunMode.Live, testOptions: null);

        var result = await _service.Handle(new RerunWorkflowRunRequest(_source, "b", Input: null, "owner"), Token);

        Assert.True(result.IsSuccess);
        var request = Assert.Single(_starter.Requests);
        Assert.Equal(WorkflowRunMode.Live, request.Mode);
        Assert.Null(request.TestOptions);
    }

    private static GraphSpec Spec() => new(Version: 1, Name: "Nightly check", Description: null, Concurrency: null, Resources: null,
        Nodes: [new GraphNode(N("t"), "manual", Title: null, []), new GraphNode(N("a"), "http", Title: null, []), new GraphNode(N("b"), "http", Title: null, [])],
        Edges: [new GraphEdge(N("t"), Output: null, N("a")), new GraphEdge(N("a"), Output: null, N("b"))]);

    private static NodeRun Row(string node, string output) =>
        new(_source, N(node), 0, NodeRunStatus.Succeeded, Input: "{\"cfg\":\"" + node + "\"}", output, Truncated: false, Error: null, Usage: null);

    // A succeeded run of revision 1 in the given mode, with one succeeded row per step.
    private async Task EndedRun(string mode, string? testOptions)
    {
        _ = (await _workflows.Create(_id, _slug, Spec(), "owner", Token)).Value;
        _ = (await _workflows.Activate(_id, 1, Token)).Value;
        var now = _clock.GetUtcNow();
        _ = (await _runs.Insert(new WorkflowRun(_source, _id, 1, "{\"kind\":\"manual\",\"by\":\"owner\"}", WorkflowRunStatus.Succeeded, Outputs: null, Error: null, ItemId: null, now, now,
            Mode: mode, TestOptions: testOptions), Token)).Value;
        foreach (var row in new[] { Row("t", "{\"kind\":\"manual\"}"), Row("a", "{\"n\":1}"), Row("b", "{\"b\":1}") })
        {
            _ = (await _runs.RecordNodeRun(row, Token)).Value;
        }
    }

    /// <summary>Admits the run into the store like the real starter and records each admitted request.</summary>
    private sealed class RecordingStarter(InMemoryWorkflowRunStore runs, TimeProvider clock) : IGraphRunStarter
    {
        public List<GraphStartRequest> Requests { get; } = [];

        public async ValueTask<Result<GraphStart>> Start(GraphStartRequest request, CancellationToken cancellationToken)
        {
            var id = WorkflowRunId.Of(request.Slug, request.Revision, request.Occurrence);
            var run = new WorkflowRun(id, request.Workflow, request.Revision, request.Trigger, WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, clock.GetUtcNow(), EndedAt: null,
                Mode: request.Mode, TestOptions: request.TestOptions);
            var admitted = await runs.Admit(run, request.Concurrency, cancellationToken);
            if (admitted.IsError)
            {
                return admitted.Error;   // a used run id (SND-GRAPH-100): the service tries the next number
            }

            Requests.Add(request);
            return new GraphStart(admitted.Value, id);
        }
    }
}
