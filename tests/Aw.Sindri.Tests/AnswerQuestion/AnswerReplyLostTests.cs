using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Redaction;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Infrastructure.Text;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Boards;
using Aw.Sindri.Tests.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.AnswerQuestion;

/// <summary>The reply to an answer is lost (issue 5659): Sindri asks the workflow which answer it took before it tells the person anything. The same answer counts as done, a different one is named, and when nobody can tell, it says so.</summary>
[Lane(TestLane.Unit)]
public sealed class AnswerReplyLostTests
{
    private const string Batch = "morning-check@1:1/each/0";
    private static readonly NodeId _ask = NodeId.From("ask");

    private readonly FakeTimeProvider _clock = new();
    private readonly InMemoryWorkflowRunStore _runs;
    private readonly FakeGraphRunAnswerer _answerer = new();
    private readonly SliceHarness _h = new();
    private readonly ViewsHarness _v = new();
    private readonly QuestionDelivery _delivery;

    public AnswerReplyLostTests()
    {
        _runs = new InMemoryWorkflowRunStore(_clock);
        _delivery = Delivery(_answerer);
    }

    private QuestionDelivery Delivery(IGraphRunAnswerer answerer) =>
        new(_runs, new QuestionAsks(_v.Views, _h.Store, _h.Events), new AnswerRoutes(answerer, new NoCardReplies()), _h.Store, _h.Held, _h.Events, new RedactingScrubber(Redactor.Default));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_answer_the_workflow_took_is_done_and_recorded_though_its_reply_was_lost()
    {
        var answer = Yes(await AskedRun());
        _answerer.Fail = SindriErrors.EngineUnavailable.With("the reply was lost");
        _answerer.Held = answer;

        var delivered = await _delivery.Deliver(answer, expected: null, Token);

        Assert.True(delivered.IsSuccess, delivered.IsError ? delivered.Error.Message : null);
        Assert.Equal("yes", delivered.Value);
        _ = Assert.Single(_h.Store.Events, IsAnswered);
    }

    [Theory]
    [InlineData(WorkflowRunStatus.Running)]
    [InlineData(WorkflowRunStatus.Succeeded)]
    public async Task The_same_answer_sent_again_is_done_and_recorded_once_even_when_the_run_has_ended(WorkflowRunStatus status)
    {
        var answer = Yes(await AskedRun(status));
        _answerer.Fail = SindriErrors.GraphNotWaiting.With("'ask' is not waiting for an answer");
        _answerer.Held = answer;

        var first = await _delivery.Deliver(answer, expected: null, Token);
        var again = await _delivery.Deliver(answer, expected: null, Token);

        Assert.Equal((true, true), (first.IsSuccess, again.IsSuccess));
        _ = Assert.Single(_h.Store.Events, IsAnswered);
    }

    [Theory]
    [InlineData(WorkflowRunStatus.Running)]
    [InlineData(WorkflowRunStatus.Succeeded)]
    public async Task The_same_answer_to_a_loop_item_sent_again_is_done_and_recorded_once(WorkflowRunStatus status)
    {
        var answer = Yes(await AskedRun(status, item: 2)) with { Item = 2 };
        _answerer.Held = answer with { BatchWorkflow = Batch };

        _answerer.Fail = status == WorkflowRunStatus.Running ? null : SindriErrors.GraphNotWaiting.With("'ask' is not waiting for an answer");
        var first = await _delivery.Deliver(answer, expected: null, Token);
        _answerer.Fail = SindriErrors.GraphNotWaiting.With("'ask' is not waiting for an answer");
        var again = await _delivery.Deliver(answer, expected: null, Token);

        Assert.True(first.IsSuccess, first.IsError ? first.Error.Message : null);
        Assert.True(again.IsSuccess, again.IsError ? again.Error.Message : null);
        _ = Assert.Single(_h.Store.Events, IsAnswered);
    }

    [Fact]
    public async Task Another_answer_to_a_loop_item_after_it_was_recorded_is_refused_naming_what_the_run_took()
    {
        var answer = Yes(await AskedRun(item: 2)) with { Item = 2 };
        _ = await _delivery.Deliver(answer, expected: null, Token);
        _answerer.Fail = SindriErrors.GraphNotWaiting.With("'ask' is not waiting for an answer");
        _answerer.Held = answer;

        var refused = await _delivery.Deliver(answer with { Choice = "no" }, expected: null, Token);

        Assert.Equal(SindriErrors.GraphNotWaiting.Code, refused.Error.Code);
        Assert.Contains("already answered with 'yes' by human:app", refused.Error.Message, StringComparison.Ordinal);
        _ = Assert.Single(_h.Store.Events, IsAnswered);
    }

    [Theory]
    [InlineData("no", "human:app")]
    [InlineData("yes", "session:abc123")]
    public async Task Another_answer_than_the_one_taken_is_refused_naming_what_the_run_took_and_is_not_recorded(string choice, string by)
    {
        var run = await AskedRun();
        _answerer.Fail = SindriErrors.GraphNotWaiting.With("'ask' is not waiting for an answer");
        _answerer.Held = Yes(run);

        var refused = await _delivery.Deliver(new GraphAnswer(run, _ask, Text: null, choice, by), expected: null, Token);

        Assert.Equal(SindriErrors.GraphNotWaiting.Code, refused.Error.Code);
        Assert.Contains("already answered with 'yes' by human:app", refused.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(_h.Store.Events, IsAnswered);
    }

    [Theory]
    [InlineData("after the freeze")]
    [InlineData(null)]
    public async Task The_same_answer_with_another_note_is_refused_and_not_recorded(string? taken)
    {
        var run = await AskedRun();
        _answerer.Fail = SindriErrors.GraphNotWaiting.With("'ask' is not waiting for an answer");
        _answerer.Held = Yes(run) with { Note = taken };

        var refused = await _delivery.Deliver(Yes(run) with { Note = "now" }, expected: null, Token);

        Assert.Equal(SindriErrors.GraphNotWaiting.Code, refused.Error.Code);
        Assert.Contains("your note was not stored", refused.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(_h.Store.Events, IsAnswered);
    }

    [Fact]
    public async Task A_secret_in_the_answer_the_run_took_is_scrubbed_in_the_refusal()
    {
        var run = await AskedRun();
        var secret = "ghp_" + new string('a', 36);
        _answerer.Fail = SindriErrors.GraphNotWaiting.With("'ask' is not waiting for an answer");
        _answerer.Held = new GraphAnswer(run, _ask, $"token is {secret}", Choice: null, "human:app");

        var refused = await _delivery.Deliver(Yes(run), expected: null, Token);

        Assert.Contains("already answered with", refused.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(secret, refused.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_lost_reply_whose_answer_the_workflow_does_not_have_is_the_error_and_records_nothing()
    {
        var answer = Yes(await AskedRun());
        _answerer.Fail = SindriErrors.EngineUnavailable.With("the reply was lost");

        var delivered = await _delivery.Deliver(answer, expected: null, Token);

        Assert.Equal(SindriErrors.EngineUnavailable.Code, delivered.Error.Code);
        Assert.Contains("the workflow does not have your answer", delivered.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(_h.Store.Events, IsAnswered);
    }

    [Fact]
    public async Task When_the_workflow_cannot_be_asked_either_Sindri_says_it_does_not_know()
    {
        var answer = Yes(await AskedRun());
        _answerer.Fail = SindriErrors.EngineUnavailable.With("the reply was lost");
        _answerer.FailTaken = SindriErrors.EngineUnavailable.With("Temporal is down");

        var delivered = await _delivery.Deliver(answer, expected: null, Token);

        Assert.Equal(SindriErrors.EngineUnavailable.Code, delivered.Error.Code);
        Assert.Contains("Sindri doesn't know whether your answer arrived", delivered.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(_h.Store.Events, IsAnswered);
    }

    // why: a person who closes the app while the answer is on its way is one way to lose the reply; the ledger still has to say who answered
    [Fact]
    public async Task An_answer_taken_while_the_caller_went_away_is_still_recorded()
    {
        var answer = Yes(await AskedRun());
        using var caller = new CancellationTokenSource();
        var delivery = Delivery(new CallerLeaves(caller));

        var delivered = await delivery.Deliver(answer, expected: null, caller.Token);

        Assert.True(delivered.IsSuccess, delivered.IsError ? delivered.Error.Message : null);
        _ = Assert.Single(_h.Store.Events, IsAnswered);
    }

    private static bool IsAnswered(Core.Ledger.LedgerEvent recorded) => string.Equals(recorded.Envelope.Type, EventTypes.WorkflowAnswered, StringComparison.Ordinal);

    private static GraphAnswer Yes(WorkflowRunId run) => new(run, _ask, Text: null, "yes", "human:app");

    // The workflow takes the answer and the caller is gone before the reply is back.
    private sealed class CallerLeaves(CancellationTokenSource caller) : IGraphRunAnswerer
    {
        private GraphAnswer? _held;

        public async ValueTask<Result<Unit>> Answer(GraphAnswer answer, CancellationToken cancellationToken)
        {
            _held = answer;
            await caller.CancelAsync();
            return SindriErrors.EngineUnavailable.With("the call was cancelled");
        }

        public ValueTask<Result<GraphAnswer?>> Taken(GraphAnswer answer, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Result<GraphAnswer?>>(_held);
        }
    }

    // A run whose node asked its question: the run row and the ledger's 'workflow.question'.
    private async Task<WorkflowRunId> AskedRun(WorkflowRunStatus status = WorkflowRunStatus.Running, int? item = null)
    {
        var grant = await _h.HoldLease();
        var id = WorkflowRunId.Of(WorkflowSlug.From("morning-check"), 1, 1);
        _ = (await _runs.Insert(new WorkflowRun(id, WorkflowId.From("WF-00000000000000000000000000000001"), 1, "{\"kind\":\"manual\"}", status, Outputs: null, Error: null, ItemId: null, _clock.GetUtcNow(), EndedAt: null), Token)).Value;
        var question = new WorkflowQuestionPayload(id, _ask, "Ship?", ["yes", "no"], Default: null, TimeoutAt: null, "service:workflow") { Item = item, BatchWorkflow = item is null ? null : Batch };
        _ = (await _h.Store.Append(_h.Events.Entry(EventTypes.WorkflowQuestion, question, QuestionAsks.Key(EventTypes.WorkflowQuestion, id, _ask, item)), grant, Token)).Value;
        return id;
    }
}
