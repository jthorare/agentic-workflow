using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Lease;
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
    private LeaseGrant? _grant;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private GetWorkflowRunService Reads() =>
        new(_runs, new InMemoryWorkflowStore(TimeProvider.System), new FakeLaunchFiles(), new FakeAgentNodeControl(), asks: new QuestionAsks(new ViewsHarness().Views, _slice.Store, _slice.Events));

    private WaitForWorkflowRunService Service(IService<GetWorkflowRunRequest, GetWorkflowRunResponse>? reads = null) => new(reads ?? Reads(), _runs, _slice.Store, _signal, TimeProvider.System);

    private async Task Start()
    {
        _ = (await _runs.Insert(new WorkflowRun(_run, WorkflowId.From("WF-00000000000000000000000000000001"), 1, "{\"kind\":\"manual\"}", WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, TimeProvider.System.GetUtcNow(), EndedAt: null), Token)).Value;
        _ = (await _runs.RecordNodeRun(new NodeRun(_run, _ask, 0, NodeRunStatus.Running, Input: null, Output: null, Truncated: false, Error: null, Usage: null), Token)).Value;
    }

    private async Task StartCalled(WorkflowRunId child, WorkflowRunId parent)
    {
        _ = (await _runs.Insert(new WorkflowRun(child, WorkflowId.From("WF-00000000000000000000000000000002"), 1, $$"""{"kind":"call","parentRun":"{{parent.Value}}"}""", WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, TimeProvider.System.GetUtcNow(), EndedAt: null), Token)).Value;
        _ = (await _runs.RecordNodeRun(new NodeRun(child, _ask, 0, NodeRunStatus.Running, Input: null, Output: null, Truncated: false, Error: null, Usage: null), Token)).Value;
    }

    private async Task Ask(WorkflowRunId? of = null)
    {
        var run = of ?? _run;
        var grant = _grant ??= await _slice.HoldLease();
        var asked = new WorkflowQuestionPayload(run, _ask, "Ship?", ["yes", "no"], Default: null, TimeoutAt: null, "service:workflow");
        _ = (await _slice.Store.Append(_slice.Events.Entry(EventTypes.WorkflowQuestion, asked, QuestionAsks.Key(EventTypes.WorkflowQuestion, run, _ask)), grant, Token)).Value;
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
    public async Task A_question_in_a_run_this_one_called_ends_the_wait_and_names_that_run()
    {
        var child = WorkflowRunId.From("check@1:1");
        var grandchild = WorkflowRunId.From("deploy@1:1");
        await Start();
        await StartCalled(child, _run);
        await StartCalled(grandchild, child);
        await Ask(grandchild);

        var answer = (await Service().Handle(new WaitForWorkflowRunRequest(_run, TimeoutSeconds: 1), Token)).Value;

        Assert.Equal(("question", false, _run), (answer.Reason, answer.TimedOut, answer.Run));
        var question = Assert.Single(answer.Questions);
        Assert.Equal((grandchild, _ask, "Ship?"), (question.Run, question.Node, question.Question));
    }

    [Fact]
    public async Task A_question_asked_while_the_runs_are_being_read_is_not_skipped()
    {
        var child = WorkflowRunId.From("check@1:1");
        await Start();
        await StartCalled(child, _run);
        var reads = new AfterFirstRead(Reads(), async () =>
        {
            await Ask();
            await Ask(child);
            _signal.Pulse(long.MaxValue);
        });

        var answer = (await Service(reads).Handle(new WaitForWorkflowRunRequest(_run, TimeoutSeconds: 30), Token)).Value;

        Assert.Equal([_run, child], answer.Questions.Select(static q => q.Run));
    }

    [Fact]
    public async Task A_question_in_a_run_another_run_called_does_not_end_the_wait()
    {
        var other = WorkflowRunId.From("check@1:1");
        await Start();
        await StartCalled(other, WorkflowRunId.From("else@1:1"));
        await Ask(other);

        var answer = (await Service().Handle(new WaitForWorkflowRunRequest(_run, TimeoutSeconds: 1), Token)).Value;

        Assert.Equal(("timeout", true), (answer.Reason, answer.TimedOut));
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

    // runs 'then' once, between the first read's answer and what the wait does with it
    private sealed class AfterFirstRead(GetWorkflowRunService reads, Func<Task> then) : IService<GetWorkflowRunRequest, GetWorkflowRunResponse>
    {
        private Func<Task>? _then = then;

        public async ValueTask<Result<GetWorkflowRunResponse>> Handle(GetWorkflowRunRequest request, CancellationToken cancellationToken)
        {
            var answer = await reads.Handle(request, cancellationToken);
            if (_then is { } next)
            {
                _then = null;
                await next();
            }

            return answer;
        }
    }
}
