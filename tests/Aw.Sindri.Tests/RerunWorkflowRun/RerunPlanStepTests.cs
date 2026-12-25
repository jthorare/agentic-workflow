using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Graph.Templates;
using Aw.Sindri.Features.RerunWorkflowRun;
using Aw.Sindri.Testing.Workflow;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.RerunWorkflowRun;

/// <summary>"revise" on the plan question, then a re-run of 'board-plan-build' from its plan step with a reason: the question is asked again (#6373, #6370).</summary>
[Lane(TestLane.Unit)]
public sealed class RerunPlanStepTests
{
    private static readonly WorkflowId _id = WorkflowId.From("WF-00000000000000000000000000000001");
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("card-plan-build");
    private static readonly WorkflowRunId _source = WorkflowRunId.Of(_slug, 1, 1);

    private readonly FakeTimeProvider _clock = new();
    private readonly InMemoryWorkflowStore _workflows;
    private readonly InMemoryWorkflowRunStore _runs;
    private readonly RecordingStarter _starter;
    private readonly RerunWorkflowRunService _service;

    public RerunPlanStepTests()
    {
        _workflows = new InMemoryWorkflowStore(_clock);
        _runs = new InMemoryWorkflowRunStore(_clock);
        _starter = new RecordingStarter(_runs, _clock);
        _service = new RerunWorkflowRunService(_workflows, _runs, _starter);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_rerun_from_the_plan_step_asks_again_and_carries_the_reason()
    {
        await RevisedRun();

        var result = await _service.Handle(new RerunWorkflowRunRequest(_source, "work", """{"plan":"the first plan","reason":"keep the old column"}""", "owner"), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : null);
        Assert.Contains("work", result.Value.Rerun, StringComparer.Ordinal);
        Assert.Contains("decision", result.Value.Rerun, StringComparer.Ordinal);
        Assert.Contains("route", result.Value.Restored, StringComparer.Ordinal);
        var trigger = JsonNode.Parse(Assert.Single(_starter.Requests).Trigger)!;
        Assert.Equal("keep the old column", trigger["input"]!["reason"]!.GetValue<string>());
        Assert.Equal("crd-1", trigger["payload"]!["cardId"]!.GetValue<string>());
    }

    [Fact]
    public async Task An_input_over_16000_characters_is_refused()
    {
        await RevisedRun();

        var result = await _service.Handle(new RerunWorkflowRunRequest(_source, "work", "{\"reason\":\"" + new string('x', 16_000) + "\"}", "owner"), Token);

        Assert.True(result.IsError);
        Assert.Equal(SindriErrors.GraphBadPayload.Code, result.Error.Code);
        Assert.Empty(_starter.Requests);
    }

    [Fact]
    public async Task The_length_is_counted_on_the_text_not_on_its_escapes()
    {
        await RevisedRun();
        var escaped = string.Concat(Enumerable.Repeat("\\u00e9", 10_000));

        var result = await _service.Handle(new RerunWorkflowRunRequest(_source, "work", "{\"reason\":\"" + escaped + "\"}", "owner"), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : null);
    }

    private async Task RevisedRun()
    {
        _ = (await _workflows.Create(_id, _slug, GraphTemplates.Find("board-plan-build")!.Spec, "owner", Token)).Value;
        _ = (await _workflows.Activate(_id, 1, Token)).Value;
        var now = _clock.GetUtcNow();
        _ = (await _runs.Insert(new WorkflowRun(_source, _id, 1, """{"kind":"manual","by":"owner","payload":{"cardId":"crd-1"}}""", WorkflowRunStatus.Succeeded, Outputs: null, Error: null, ItemId: null, now, now,
            Mode: WorkflowRunMode.Live), Token)).Value;
        (string Node, string Output)[] ran =
        [
            ("start", "{}"), ("card", "{}"), ("route", """{"result":{"act":true}}"""), ("act", """{"result":true}"""), ("work", """{"summary":"the first plan"}"""),
            ("decision", """{"answer":"revise","answeredBy":"human:cli"}"""), ("continue_plan", """{"result":true}"""), ("human", """{"result":true}"""), ("approved", """{"result":false}"""),
            ("revise", """{"result":true}"""), ("replan", """{"summary":"another plan"}"""), ("revised", "{}"), ("revised_outcome", "{}"),
        ];
        foreach (var (node, output) in ran)
        {
            _ = (await _runs.RecordNodeRun(new NodeRun(_source, NodeId.From(node), 0, NodeRunStatus.Succeeded, Input: null, output, Truncated: false, Error: null, Usage: null), Token)).Value;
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
                return admitted.Error;
            }

            Requests.Add(request);
            return new GraphStart(admitted.Value, id);
        }
    }
}
