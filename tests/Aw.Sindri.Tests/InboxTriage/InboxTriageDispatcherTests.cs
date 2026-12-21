using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Triage;
using Aw.Sindri.Features.InboxTriage;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.InboxTriage;

/// <summary>The dispatch after a question is posted (Boards PR 7): a low-risk question starts one triage run, a high-risk one starts none, a start that fails is tried again with a bounded wait.</summary>
[Lane(TestLane.Unit)]
public sealed class InboxTriageDispatcherTests
{
    private static readonly WorkflowRunId _asker = WorkflowRunId.From("morning-check@1:1");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_low_risk_question_starts_one_triage_run_and_a_repeat_is_a_dedupe()
    {
        var (rig, starter, question) = await Ready("Which style?");
        var dispatcher = Dispatcher(rig, starter);

        var first = await dispatcher.Dispatch(question, 1, Token);
        var second = await dispatcher.Dispatch(question, 1, Token);

        Assert.Equal((TriageDispatch.Started, TriageDispatch.Deduplicated), (first.Value, second.Value));
        var started = Assert.Single(starter.Started);
        Assert.Equal(("inbox-triage", 1), (started.Slug.Value, started.Revision));
        Assert.Contains("\"key\":\"question:morning-check@1:1:ask\"", started.Trigger, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_high_risk_question_starts_nothing()
    {
        var (rig, starter, question) = await Ready("Deploy to prod?");

        var done = await Dispatcher(rig, starter).Dispatch(question, 1, Token);

        Assert.Equal(TriageDispatch.Held, done.Value);
        Assert.Empty(starter.Started);
    }

    [Fact]
    public async Task A_question_whose_node_declares_an_unknown_verb_starts_nothing()
    {
        var (rig, starter, question) = await Ready("Which style?", action: "nuke-the-cache");

        var done = await Dispatcher(rig, starter).Dispatch(question, 1, Token);

        Assert.Equal(TriageDispatch.Held, done.Value);
        Assert.Empty(starter.Started);
    }

    [Fact]
    public async Task A_question_the_triage_workflow_asks_itself_starts_nothing()
    {
        var rig = await TriageRig.Start();
        await rig.Activate();
        var starter = new Starter(rig);
        var own = Question("Which style?") with { Run = WorkflowRunId.From("inbox-triage@1:5") };
        _ = await rig.Question(own);

        var done = await Dispatcher(rig, starter).Dispatch(own, 1, Token);

        Assert.Equal(TriageDispatch.Held, done.Value);
        Assert.Empty(starter.Started);
    }

    [Fact]
    public async Task With_no_active_triage_workflow_the_owner_answers()
    {
        var rig = await TriageRig.Start();
        var starter = new Starter(rig);
        _ = await rig.Question(Question("Which style?"));

        var done = await Dispatcher(rig, starter).Dispatch(Question("Which style?"), 1, Token);

        Assert.Equal(TriageDispatch.NoWorkflow, done.Value);
        Assert.Empty(starter.Started);
    }

    [Fact]
    public async Task An_owner_reopen_is_the_next_attempt_and_starts_a_second_run_of_the_same_question()
    {
        var rig = await TriageRig.Start();
        await rig.Activate();
        var starter = new Starter(rig);
        var question = Question("Which style?");
        var dispatcher = Dispatcher(rig, starter);
        await rig.V.Fold(EventTypes.TriageReopened, new TriageReopened(await rig.HeldLowRisk(question.Run)));

        var first = await dispatcher.Dispatch(question, 2, Token);
        var again = await dispatcher.Dispatch(question, 2, Token);

        Assert.Equal((TriageDispatch.Started, TriageDispatch.Deduplicated), (first.Value, again.Value));
        _ = Assert.Single(starter.Started);
        Assert.NotEqual(GraphOccurrence.Of("triage:question:morning-check@1:1:ask:1"), starter.Started[0].Occurrence);
    }

    [Fact]
    public async Task A_question_the_views_have_not_folded_yet_waits_and_then_starts()
    {
        var rig = await TriageRig.Start();
        await rig.Activate();
        var starter = new Starter(rig);
        var clock = new FakeTimeProvider();
        var pending = Dispatcher(rig, starter, clock).Dispatch(Question("Which style?"), 1, Token).AsTask();

        await Task.Delay(50, Token);
        Assert.False(pending.IsCompleted);
        Assert.Equal(0, starter.Calls);
        _ = await rig.Question(Question("Which style?"));
        clock.Advance(TimeSpan.FromSeconds(1));
        var done = await pending;

        Assert.Equal(TriageDispatch.Started, done.Value);
    }

    [Fact]
    public async Task A_question_that_never_reaches_the_views_gives_up_with_not_found_after_the_tries()
    {
        var rig = await TriageRig.Start();
        await rig.Activate();
        var clock = new FakeTimeProvider();
        var pending = Dispatcher(rig, new Starter(rig), clock).Dispatch(Question("Which style?"), 1, Token).AsTask();

        await Task.Delay(50, Token);
        clock.Advance(TimeSpan.FromSeconds(1));
        await Task.Delay(50, Token);
        clock.Advance(TimeSpan.FromSeconds(4));
        var done = await pending;

        Assert.Equal(SindriErrors.TriageNotFound.Code, done.Error.Code);
    }

    [Fact]
    public async Task A_failed_start_is_tried_again_after_one_second_then_four_and_then_gives_up()
    {
        var (rig, starter, question) = await Ready("Which style?", failures: 99);
        var clock = new FakeTimeProvider();
        var pending = Dispatcher(rig, starter, clock).Dispatch(question, 1, Token).AsTask();

        await Settle(starter, tries: 1);
        Assert.False(pending.IsCompleted);
        clock.Advance(TimeSpan.FromSeconds(1));
        await Settle(starter, tries: 2);
        Assert.False(pending.IsCompleted);
        clock.Advance(TimeSpan.FromSeconds(4));
        var done = await pending;

        Assert.Equal(SindriErrors.ServiceFailed.Code, done.Error.Code);
        Assert.Equal(InboxTriageDispatcher.Tries, starter.Calls);
    }

    [Fact]
    public async Task A_start_that_works_on_the_second_try_is_started()
    {
        var (rig, starter, question) = await Ready("Which style?", failures: 1);
        var clock = new FakeTimeProvider();
        var pending = Dispatcher(rig, starter, clock).Dispatch(question, 1, Token).AsTask();

        await Settle(starter, tries: 1);
        clock.Advance(TimeSpan.FromSeconds(1));
        var done = await pending;

        Assert.Equal(TriageDispatch.Started, done.Value);
        Assert.Equal(2, starter.Calls);
    }

    private static async Task<(TriageRig Rig, Starter Starter, WorkflowQuestionPayload Question)> Ready(string text, string? action = null, int failures = 0)
    {
        var rig = await TriageRig.Start();
        await rig.Activate();
        var question = Question(text) with { Action = action };
        _ = await rig.Question(question);
        return (rig, new Starter(rig) { Failures = failures }, question);
    }

    private static InboxTriageDispatcher Dispatcher(TriageRig rig, Starter starter, FakeTimeProvider? clock = null) => new(rig.Workflows, starter, rig.V.Views, clock ?? new FakeTimeProvider());

    private static WorkflowQuestionPayload Question(string text) =>
        new(_asker, NodeId.From("ask"), text, ["short", "long"], Default: null, TimeoutAt: null, "service:workflow");

    // lets the dispatcher reach its wait: the starter has seen the try
    private static async Task Settle(Starter starter, int tries)
    {
        for (var i = 0; i < 200 && starter.Calls < tries; i++)
        {
            await Task.Delay(5, Token);
        }

        Assert.True(starter.Calls >= tries);
    }

    /// <summary>Admits the run into the store like the real starter, after the failures a test asks for.</summary>
    private sealed class Starter(TriageRig rig) : IGraphRunStarter
    {
        private int _calls;

        public List<GraphStartRequest> Started { get; } = [];

        public int Failures { get; init; }

        public int Calls => Volatile.Read(ref _calls);

        public async ValueTask<Result<GraphStart>> Start(GraphStartRequest request, CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _calls) <= Failures)
            {
                return SindriErrors.ServiceFailed.With("the engine is not ready");
            }

            var id = WorkflowRunId.Of(request.Slug, request.Revision, request.Occurrence);
            var run = new WorkflowRun(id, request.Workflow, request.Revision, request.Trigger, WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, rig.Slice.Clock.GetUtcNow(), EndedAt: null);
            var admitted = await rig.Runs.Admit(run, request.Concurrency, cancellationToken);
            if (admitted.IsError)
            {
                return admitted.Error;
            }

            Started.Add(request);
            return new GraphStart(admitted.Value, id);
        }
    }
}
