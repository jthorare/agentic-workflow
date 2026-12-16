using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Features.GetWorkflowRun;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Workflow;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.GetWorkflowRun;

/// <summary>The run read says whether the run was live or a test (Workflows page spec §3.2; #3198), so the page can label it "test N".</summary>
[Lane(TestLane.Unit)]
public sealed class GetWorkflowRunModeTests
{
    private static readonly WorkflowId _id = WorkflowId.From("WF-00000000000000000000000000000001");
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("sum");
    private static readonly DateTimeOffset _start = new(2026, 11, 14, 8, 40, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(_start);
    private readonly InMemoryWorkflowRunStore _runs;
    private readonly GetWorkflowRunService _service;

    public GetWorkflowRunModeTests()
    {
        _runs = new InMemoryWorkflowRunStore(_clock);
        _service = new GetWorkflowRunService(_runs, new InMemoryWorkflowStore(_clock), new FakeLaunchFiles(), new FakeAgentNodeControl());
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(7, WorkflowRunMode.Live)]
    [InlineData(1_000_000_000, WorkflowRunMode.Test)]
    public async Task The_run_says_its_mode(int occurrence, string mode)
    {
        var id = WorkflowRunId.Of(_slug, 1, occurrence);
        _ = (await _runs.Insert(new WorkflowRun(id, _id, 1, "{\"kind\":\"manual\",\"by\":\"owner\"}", WorkflowRunStatus.Succeeded, Outputs: null, Error: null, ItemId: null, _start, EndedAt: null, mode), Token)).Value;

        var shown = (await _service.Handle(new GetWorkflowRunRequest(id), Token)).Value;

        Assert.Equal(mode, shown.Mode);
    }
}
