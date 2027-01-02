using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Resume;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Features.WorkflowResume;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.WorkflowResume;

/// <summary>Issue #5252: exact-once resume after owner answer — atomic intent claim, race safety, binding checks, stop guards, and rollout switch.</summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowResumeServiceTests
{
    private readonly WorkflowResumeHarness _h = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Owner_answer_persists_intent_delivers_once_with_delivery_key_and_records_answered()
    {
        var (_, run, qSeq) = await _h.SeedWaitingRun(Token, itemId: WorkflowResumeHarness.Item);
        await _h.SeedCardAndWorktree(handsOff: false, version: 2, branch: "feat/deploy-fix");

        var result = await _h.CreateService().Handle(
            new ResumeWorkflowRequest(run.Id, WorkflowResumeHarness.AskNode, Text: null, Choice: "ship", qSeq,
                ExpectedAttempt: 1, ExpectedActor: _h.OwnerCallerContext.Actor,
                Card: WorkflowResumeHarness.Card, ExpectedCardVersion: 2, ExpectedBranch: "feat/deploy-fix"), Token);

        Assert.True(result.IsSuccess);
        Assert.Equal(("ship", _h.OwnerCallerContext.Actor, "resumed", qSeq),
            (result.Value.Answer, result.Value.AnsweredBy, result.Value.Status, result.Value.QuestionSequence));
        var delivered = Assert.Single(_h.Answerer.Answers);
        Assert.Equal(WorkflowResumeKeys.DeliveryKey(run.Id, WorkflowResumeHarness.AskNode, item: null, qSeq), delivered.DeliveryKey);
        Assert.Contains(_h.Slice.Store.Events, e => string.Equals(e.Envelope.Type, EventTypes.WorkflowResumeRequested, StringComparison.Ordinal));
        Assert.Contains(_h.Slice.Store.Events, e => string.Equals(e.Envelope.Type, EventTypes.WorkflowAnswered, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_agent_session_never_answers_a_question_for_the_owner_only(bool humanOnly)
    {
        var (_, run, qSeq) = await _h.SeedWaitingRun(Token, humanOnly: humanOnly);

        var result = await _h.CreateService(A.Caller().Session().Build()).Handle(new ResumeWorkflowRequest(run.Id, WorkflowResumeHarness.AskNode, Text: null, Choice: "ship", qSeq), Token);

        Assert.Equal(!humanOnly, result.IsSuccess);
        Assert.Equal(humanOnly ? 0 : 1, _h.Answerer.Answers.Count);
        Assert.Equal(!humanOnly, _h.Slice.Store.Events.Any(static e => e.Envelope.Type == EventTypes.WorkflowResumeRequested));
    }

    [Fact]
    public async Task Two_racing_clients_answering_simultaneously_produce_exactly_one_continuation()
    {
        var (_, run, qSeq) = await _h.SeedWaitingRun(Token);
        await _h.SeedCardAndWorktree();
        using var barrier = new Barrier(2);
        var slowAnswerer = new DelayedAnswerer(TimeSpan.FromMilliseconds(40));
        var svc1 = _h.CreateService(answerer: slowAnswerer);
        var svc2 = _h.CreateService(answerer: slowAnswerer);
        var req = new ResumeWorkflowRequest(run.Id, WorkflowResumeHarness.AskNode, Text: null, Choice: "ship", qSeq,
            Card: WorkflowResumeHarness.Card, ExpectedCardVersion: 1, ExpectedBranch: "feat/deploy-fix");

        var t1 = Task.Run(async () =>
        {
            barrier.SignalAndWait(Token);
            return await svc1.Handle(req, Token);
        }, Token);
        var t2 = Task.Run(async () =>
        {
            barrier.SignalAndWait(Token);
            return await svc2.Handle(req, Token);
        }, Token);
        var results = await Task.WhenAll(t1, t2);

        Assert.Equal(1, results.Count(static r => r.IsSuccess));
        var loser = Assert.Single(results, static r => r.IsError);
        Assert.Equal(SindriErrors.GraphResumeAlreadyClaimed.Code, loser.Error.Code);
        Assert.Equal(1, slowAnswerer.CallCount);
        _ = Assert.Single(_h.Slice.Store.Events, e => string.Equals(e.Envelope.Type, EventTypes.WorkflowResumeRequested, StringComparison.Ordinal));
        _ = Assert.Single(_h.Slice.Store.Events, e => string.Equals(e.Envelope.Type, EventTypes.WorkflowAnswered, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_secret_in_free_text_is_scrubbed_in_intent_and_answered_but_delivered_live()
    {
        var (_, run, qSeq) = await _h.SeedWaitingRun(Token, choices: []);
        var secret = "ghp_" + new string('z', 36);

        var result = await _h.CreateService().Handle(
            new ResumeWorkflowRequest(run.Id, WorkflowResumeHarness.AskNode, Text: $"use {secret}", Choice: null, qSeq), Token);

        Assert.True(result.IsSuccess);
        Assert.Equal($"use {secret}", Assert.Single(_h.Answerer.Answers).Text);
        Assert.All(_h.Slice.Store.Events, e => Assert.DoesNotContain(secret, e.Envelope.Payload, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Stale_question_version_and_wrong_attempt_are_refused_preserving_prior_evidence()
    {
        var (_, run, qSeq) = await _h.SeedWaitingRun(Token, occurrence: 2);

        var staleVersion = await _h.CreateService().Handle(
            new ResumeWorkflowRequest(run.Id, WorkflowResumeHarness.AskNode, Text: null, Choice: "ship", qSeq + 99), Token);
        var wrongAttempt = await _h.CreateService().Handle(
            new ResumeWorkflowRequest(run.Id, WorkflowResumeHarness.AskNode, Text: null, Choice: "ship", qSeq, ExpectedAttempt: 1), Token);

        Assert.Equal(SindriErrors.GraphQuestionVersionMismatch.Code, staleVersion.Error.Code);
        Assert.Equal(SindriErrors.GraphWorkflowReplaced.Code, wrongAttempt.Error.Code);
        Assert.Empty(_h.Answerer.Answers);
        _ = Assert.Single(_h.Slice.Store.Events);
    }

    [Fact]
    public async Task Changed_branch_stops_cleanly_with_actionable_reason_and_preserves_evidence()
    {
        var (_, run, qSeq) = await _h.SeedWaitingRun(Token);
        await _h.SeedCardAndWorktree(branch: "feat/deploy-fix");
        _h.BranchReader.OverrideBranch = "feat/unrelated-branch";

        var result = await _h.CreateService().Handle(
            new ResumeWorkflowRequest(run.Id, WorkflowResumeHarness.AskNode, Text: null, Choice: "ship", qSeq,
                Card: WorkflowResumeHarness.Card, ExpectedCardVersion: 1, ExpectedBranch: "feat/deploy-fix"), Token);

        Assert.Equal(SindriErrors.GraphResumeBranchChanged.Code, result.Error.Code);
        Assert.Contains("feat/deploy-fix", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains("feat/unrelated-branch", result.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_h.Answerer.Answers);
        _ = Assert.Single(_h.Slice.Store.Events);
    }

    [Fact]
    public async Task Expired_question_stops_cleanly_and_preserves_evidence()
    {
        var timeoutAt = _h.Clock.GetUtcNow().AddMinutes(5);
        var (_, run, qSeq) = await _h.SeedWaitingRun(Token, timeoutAt: timeoutAt);
        _h.Clock.Advance(TimeSpan.FromMinutes(6));

        var result = await _h.CreateService().Handle(
            new ResumeWorkflowRequest(run.Id, WorkflowResumeHarness.AskNode, Text: null, Choice: "ship", qSeq), Token);

        Assert.Equal(SindriErrors.GraphQuestionExpired.Code, result.Error.Code);
        Assert.Empty(_h.Answerer.Answers);
        _ = Assert.Single(_h.Slice.Store.Events);
    }

    [Fact]
    public async Task Paused_hands_off_card_and_stale_card_version_stop_cleanly()
    {
        var (_, run, qSeq) = await _h.SeedWaitingRun(Token, itemId: WorkflowResumeHarness.Item);
        await _h.SeedCardAndWorktree(handsOff: true, version: 3);

        // Even without passing Card explicitly, the run's linked item resolves the paused card
        var pausedImplicit = await _h.CreateService().Handle(
            new ResumeWorkflowRequest(run.Id, WorkflowResumeHarness.AskNode, Text: null, Choice: "ship", qSeq), Token);

        await _h.SeedCardAndWorktree(handsOff: false, version: 4);
        var staleCardVersion = await _h.CreateService().Handle(
            new ResumeWorkflowRequest(run.Id, WorkflowResumeHarness.AskNode, Text: null, Choice: "ship", qSeq,
                Card: WorkflowResumeHarness.Card, ExpectedCardVersion: 3), Token);

        Assert.Equal(SindriErrors.GraphResumeCardPaused.Code, pausedImplicit.Error.Code);
        Assert.Equal(SindriErrors.GraphResumeCardPaused.Code, staleCardVersion.Error.Code);
        Assert.Empty(_h.Answerer.Answers);
        _ = Assert.Single(_h.Slice.Store.Events);
    }

    [Fact]
    public async Task Resume_stops_when_the_only_linked_card_is_hands_off_on_an_assigned_board()
    {
        var (_, run, qSeq) = await _h.SeedWaitingRun(Token, itemId: WorkflowResumeHarness.Item);
        await _h.Views.Fold(EventTypes.BoardCreated, new BoardCreated(WorkflowResumeHarness.Board, "Mine", ["in_progress"], Repo: null,
            Assignee: new BoardAssignee("workspace-1", "viewer-1", "acme")));
        await _h.SeedCardAndWorktree(handsOff: true, version: 3);

        var result = await _h.CreateService().Handle(
            new ResumeWorkflowRequest(run.Id, WorkflowResumeHarness.AskNode, Text: null, Choice: "ship", qSeq), Token);

        Assert.Equal(SindriErrors.GraphResumeCardPaused.Code, result.Error.Code);
        Assert.Empty(_h.Answerer.Answers);
    }

    [Fact]
    public async Task Replaced_workflow_revision_archived_workflow_and_completed_run_stop_cleanly()
    {
        var (_, run, qSeq) = await _h.SeedWaitingRun(Token);
        _ = (await _h.Workflows.Save(WorkflowResumeHarness.Workflow, baseRevision: 1, WorkflowResumeHarness.SimpleSpec(), "owner", Token)).Value;
        _ = (await _h.Workflows.Activate(WorkflowResumeHarness.Workflow, revision: 2, Token)).Value;

        var replaced = await _h.CreateService().Handle(
            new ResumeWorkflowRequest(run.Id, WorkflowResumeHarness.AskNode, Text: null, Choice: "ship", qSeq), Token);

        _ = (await _h.Workflows.Archive(WorkflowResumeHarness.Workflow, Token)).Value;
        var archived = await _h.CreateService().Handle(
            new ResumeWorkflowRequest(run.Id, WorkflowResumeHarness.AskNode, Text: null, Choice: "ship", qSeq), Token);

        _ = (await _h.Runs.SetStatus(run.Id, WorkflowRunStatus.Succeeded, outputs: null, error: null, Token)).Value;
        var ended = await _h.CreateService().Handle(
            new ResumeWorkflowRequest(run.Id, WorkflowResumeHarness.AskNode, Text: null, Choice: "ship", qSeq), Token);

        Assert.Equal(SindriErrors.GraphWorkflowReplaced.Code, replaced.Error.Code);
        Assert.Equal(SindriErrors.GraphWorkflowReplaced.Code, archived.Error.Code);
        Assert.Equal(SindriErrors.GraphRunEnded.Code, ended.Error.Code);
        Assert.Empty(_h.Answerer.Answers);
        _ = Assert.Single(_h.Slice.Store.Events);
    }

    [Fact]
    public async Task Disabling_via_switch_refuses_without_mutating_cards_decisions_or_history()
    {
        var (_, run, qSeq) = await _h.SeedWaitingRun(Token);
        await _h.SeedCardAndWorktree();
        _h.Switch.Off = true;

        var result = await _h.CreateService().Handle(
            new ResumeWorkflowRequest(run.Id, WorkflowResumeHarness.AskNode, Text: null, Choice: "ship", qSeq), Token);

        Assert.Equal(SindriErrors.GraphResumeDisabled.Code, result.Error.Code);
        Assert.Empty(_h.Answerer.Answers);
        _ = Assert.Single(_h.Slice.Store.Events);
        var card = (await _h.Views.Views.Get<BoardCardRow>(Core.Views.ViewNames.BoardCards, WorkflowResumeHarness.Card.Value, Token)).Value;
        Assert.NotNull(card);
        Assert.Equal(1L, card.Version);
    }

    private sealed class DelayedAnswerer(TimeSpan delay) : IGraphRunAnswerer
    {
        private int _calls;

        public int CallCount => Volatile.Read(ref _calls);

        public async ValueTask<Result<Unit>> Answer(GraphAnswer answer, CancellationToken cancellationToken)
        {
            _ = Interlocked.Increment(ref _calls);
            await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            return Unit.Value;
        }

        public ValueTask<Result<GraphAnswer?>> Taken(GraphAnswer answer, CancellationToken cancellationToken) => ValueTask.FromResult<Result<GraphAnswer?>>((GraphAnswer?)null);
    }
}
