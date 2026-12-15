using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Features.GetWorkflow;
using Aw.Sindri.Testing.Workflow;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.GetWorkflow;

/// <summary>
/// 'tested' on the workflow view (Workflows page spec §3.2, §5.3; #3198): set when the newest ended test of the shown revision passed, with the mode it ran in;
/// a later failed test clears it, and another revision's tests do not count.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class GetWorkflowTestedTests
{
    private static readonly WorkflowId _id = WorkflowId.From("WF-00000000000000000000000000000001");
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("morning-check");

    private readonly FakeTimeProvider _clock = new();
    private readonly InMemoryWorkflowStore _workflows;
    private readonly InMemoryWorkflowRunStore _runs;
    private readonly GetWorkflowService _service;

    public GetWorkflowTestedTests()
    {
        _workflows = new InMemoryWorkflowStore(_clock);
        _runs = new InMemoryWorkflowRunStore(_clock);
        _service = new GetWorkflowService(_workflows, new Catalog(new ManualBlock()), _clock, _runs);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_revision_that_was_never_tested_is_not_tested()
    {
        await Create();

        var shown = (await _service.Handle(new GetWorkflowRequest(_slug), Token)).Value;

        Assert.Null(shown.Tested);
    }

    [Fact]
    public async Task A_passed_fenced_test_marks_the_revision_tested_with_its_run_and_mode()
    {
        await Create();
        await Test(revision: 1, 1_000_000_000, WorkflowRunStatus.Succeeded, minute: 1, "{\"withModel\":false,\"withAgents\":false}");

        var shown = (await _service.Handle(new GetWorkflowRequest(_slug), Token)).Value;

        Assert.NotNull(shown.Tested);
        Assert.Equal(WorkflowRunId.Of(_slug, 1, 1_000_000_000), shown.Tested.Run);
        Assert.Equal("fenced", shown.Tested.Mode);
    }

    [Theory]
    [InlineData("{\"withModel\":true,\"withAgents\":false}", "model")]
    [InlineData("{\"withModel\":true,\"withAgents\":true}", "agents")]
    [InlineData("{\"withModel\":false,\"withAgents\":true}", "agents")]
    [InlineData(null, "fenced")]
    public async Task The_mode_names_how_the_test_ran(string? options, string mode)
    {
        await Create();
        await Test(revision: 1, 1_000_000_000, WorkflowRunStatus.Succeeded, minute: 1, options);

        var shown = (await _service.Handle(new GetWorkflowRequest(_slug), Token)).Value;

        Assert.Equal(mode, shown.Tested?.Mode);
    }

    [Fact]
    public async Task A_later_failed_test_clears_it_and_a_later_pass_sets_it_again()
    {
        await Create();
        await Test(revision: 1, 1_000_000_000, WorkflowRunStatus.Succeeded, minute: 1, options: null);
        await Test(revision: 1, 1_000_000_001, WorkflowRunStatus.Failed, minute: 2, options: null);

        var failed = (await _service.Handle(new GetWorkflowRequest(_slug), Token)).Value;
        await Test(revision: 1, 1_000_000_002, WorkflowRunStatus.Succeeded, minute: 3, options: null);
        var passed = (await _service.Handle(new GetWorkflowRequest(_slug), Token)).Value;

        Assert.Null(failed.Tested);
        Assert.Equal(WorkflowRunId.Of(_slug, 1, 1_000_000_002), passed.Tested?.Run);
    }

    [Fact]
    public async Task A_test_still_running_does_not_clear_the_last_pass()
    {
        await Create();
        await Test(revision: 1, 1_000_000_000, WorkflowRunStatus.Succeeded, minute: 1, options: null);
        await Test(revision: 1, 1_000_000_001, WorkflowRunStatus.Running, minute: 2, options: null);

        var shown = (await _service.Handle(new GetWorkflowRequest(_slug), Token)).Value;

        Assert.Equal(WorkflowRunId.Of(_slug, 1, 1_000_000_000), shown.Tested?.Run);
    }

    [Fact]
    public async Task Another_revisions_pass_does_not_make_this_one_tested()
    {
        await Create();
        _ = (await _workflows.Save(_id, 1, Spec(), "owner", Token)).Value;
        await Test(revision: 1, 1_000_000_000, WorkflowRunStatus.Succeeded, minute: 1, options: null);

        var one = (await _service.Handle(new GetWorkflowRequest(_slug, Revision: 1), Token)).Value;
        var two = (await _service.Handle(new GetWorkflowRequest(_slug, Revision: 2), Token)).Value;

        Assert.NotNull(one.Tested);
        Assert.Null(two.Tested);
    }

    [Fact]
    public async Task A_live_run_is_never_a_test()
    {
        await Create();
        _ = (await _runs.Insert(new WorkflowRun(WorkflowRunId.Of(_slug, 1, 1), _id, 1, "{\"kind\":\"manual\"}", WorkflowRunStatus.Succeeded, Outputs: null, Error: null, ItemId: null, KnownInstants.Epoch, EndedAt: null), Token)).Value;

        var shown = (await _service.Handle(new GetWorkflowRequest(_slug), Token)).Value;

        Assert.Null(shown.Tested);
    }

    private async Task Test(int revision, int occurrence, WorkflowRunStatus status, int minute, string? options) =>
        _ = (await _runs.Insert(new WorkflowRun(WorkflowRunId.Of(_slug, revision, occurrence), _id, revision, "{\"kind\":\"manual\"}", status, Outputs: null, Error: null, ItemId: null,
            KnownInstants.Epoch + TimeSpan.FromMinutes(minute), EndedAt: null, WorkflowRunMode.Test, options), Token)).Value;

    private async Task Create() => _ = (await _workflows.Create(_id, _slug, Spec(), "owner", Token)).Value;

    private static GraphSpec Spec() =>
        new(Version: 1, "Morning check", Description: null, Concurrency: null, Resources: null, Nodes: [new GraphNode(NodeId.From("start"), "manual", Title: null, [])], Edges: []);

    private sealed class Catalog(params IGraphBlockType[] blocks) : IGraphBlockCatalog
    {
        public IReadOnlyDictionary<string, IGraphBlockType> Types { get; } = blocks.ToDictionary(static b => b.Type, StringComparer.Ordinal);
    }
}
