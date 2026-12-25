using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Features.GetWorkflowRun;
using Aw.Sindri.Features.WaitForWorkflowRun;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.WaitForWorkflowRun;

/// <summary>One call waits until a run asks something or ends (issue 6379).</summary>
[Lane(TestLane.Unit)]
public sealed class WaitForWorkflowRunServiceTests
{
    private static readonly WorkflowRunId _run = WorkflowRunId.From("sum@1:2");
    private static readonly NodeId _ask = NodeId.From("signoff");

    private readonly SliceHarness _slice = new();
    private readonly InMemoryWorkflowRunStore _runs = new(TimeProvider.System);
    private readonly LedgerSignal _signal = new(TimeProvider.System);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private WaitForWorkflowRunService Service() => new(
        new GetWorkflowRunService(_runs, new InMemoryWorkflowStore(TimeProvider.System), new FakeLaunchFiles(), new FakeAgentNodeControl(), asks: new QuestionAsks(new ViewsHarness().Views, _slice.Store, _slice.Events)),
        _slice.Store, _signal, TimeProvider.System);

    private async Task Start()
    {
        _ = (await _runs.Insert(new WorkflowRun(_run, WorkflowId.From("WF-00000000000000000000000000000001"), 1, "{\"kind\":\"manual\"}", WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, TimeProvider.System.GetUtcNow(), EndedAt: null), Token)).Value;
        _ = (await _runs.RecordNodeRun(new NodeRun(_run, _ask, 0, NodeRunStatus.Running, Input: null, Output: null, Truncated: false, Error: null, Usage: null), Token)).Value;
    }

    private async Task Ask()
    {
        var grant = await _slice.HoldLease();
        var asked = new WorkflowQuestionPayload(_run, _ask, "Ship?", ["yes", "no"], Default: null, TimeoutAt: null, "service:workflow");
        _ = (await _slice.Store.Append(_slice.Events.Entry(EventTypes.WorkflowQuestion, asked, QuestionAsks.Key(EventTypes.WorkflowQuestion, _run, _ask)), grant, Token)).Value;
    }

    [Fact]
    public async Task An_open_question_answers_at_once_with_its_node_choices_and_version()
    {
        await Start();
        await Ask();

        var answer = (await Service().Handle(new WaitForWorkflowRunRequest(_run), Token)).Value;

        Assert.Equal(("question", false, "waiting"), (answer.Reason, answer.TimedOut, answer.Status));
        var question = Assert.Single(answer.Questions);
        Assert.Equal((_ask, "Ship?"), (question.Node, question.Question));
        Assert.Null(question.Item);
        Assert.Equal(["yes", "no"], question.Choices);
        Assert.True(question.Ask > 0);
    }

    [Fact]
    public async Task The_question_the_caller_already_saw_does_not_come_twice()
    {
        await Start();
        await Ask();
        var seen = Assert.Single((await Service().Handle(new WaitForWorkflowRunRequest(_run), Token)).Value.Questions).Ask;

        var answer = (await Service().Handle(new WaitForWorkflowRunRequest(_run, TimeoutSeconds: 1, After: seen), Token)).Value;

        Assert.Equal(("timeout", true), (answer.Reason, answer.TimedOut));
        Assert.Empty(answer.Questions);
    }

    [Fact]
    public async Task A_run_that_ends_while_the_call_waits_answers_with_its_outcome()
    {
        await Start();
        var waiting = Service().Handle(new WaitForWorkflowRunRequest(_run, TimeoutSeconds: 60), Token).AsTask();

        _ = (await _runs.SetStatus(_run, WorkflowRunStatus.Failed, "{\"count\":3}", "node 'signoff' failed", Token)).Value;
        _signal.Pulse(long.MaxValue);
        var answer = (await waiting.WaitAsync(TimeSpan.FromSeconds(30), Token)).Value;

        Assert.Equal(("ended", "failed", false), (answer.Reason, answer.Status, answer.TimedOut));
        Assert.Equal("node 'signoff' failed", answer.Error);
        Assert.Equal(3, answer.Outputs!["count"]!.GetValue<int>());
    }

    [Fact]
    public async Task An_unknown_run_is_refused_at_once()
    {
        var result = await Service().Handle(new WaitForWorkflowRunRequest(_run), Token);

        Assert.Equal(SindriErrors.GraphRunNotFound.Code, result.Error.Code);
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(601, null)]
    [InlineData(null, -1L)]
    public async Task A_timeout_or_version_out_of_range_is_refused(int? timeout, long? after)
    {
        var result = await Service().Handle(new WaitForWorkflowRunRequest(_run, timeout, after), Token);

        Assert.Equal(SindriErrors.InvalidInput.Code, result.Error.Code);
    }
}
