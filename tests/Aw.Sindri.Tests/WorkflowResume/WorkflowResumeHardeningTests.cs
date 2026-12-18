using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Redaction;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Resume;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.WorkflowResume;
using Aw.Sindri.Infrastructure.Text;
using Aw.Sindri.Infrastructure.WorkflowResume;

namespace Aw.Sindri.Tests.WorkflowResume;

/// <summary>
/// Review-hardening unit tests for #5252:
/// blank text normalization alongside choice, recoverable stopped-intent retry (attempt 2), BoardPipeline trigger payload.cardId lookup,
/// reconciler deferral when views lag/rebuild, EnvWorkflowResumeSwitch parsing, and refcounted delivery gate cleanup.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowResumeHardeningTests
{
    private readonly WorkflowResumeHarness _h = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Blank_text_alongside_choice_normalizes_to_null_and_delivers_the_choice()
    {
        var (_, run, qSeq) = await _h.SeedWaitingRun(Token);

        var result = await _h.CreateService().Handle(
            new ResumeWorkflowRequest(run.Id, WorkflowResumeHarness.AskNode, Text: "   ", Choice: "ship", qSeq), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal("ship", result.Value.Answer);
        var delivered = Assert.Single(_h.Answerer.Answers);
        Assert.Null(delivered.Text);
        Assert.Equal("ship", delivered.Choice);
    }

    [Fact]
    public async Task Recoverable_stopped_intent_allows_owner_retry_once_the_card_is_unpaused()
    {
        var (grant, run, qSeq) = await _h.SeedWaitingRun(Token);
        await _h.SeedCardAndWorktree(handsOff: true, version: 2, branch: "feat/deploy-fix");
        var intent = new WorkflowResumeIntentPayload(run.Id, WorkflowResumeHarness.AskNode, qSeq,
            Text: null, Choice: "ship", _h.OwnerCallerContext.Actor,
            WorkflowResumeKeys.DeliveryKey(run.Id, WorkflowResumeHarness.AskNode, item: null, qSeq))
        {
            Card = WorkflowResumeHarness.Card,
            ExpectedCardVersion = 1,
        };
        _ = (await _h.Slice.Store.Append(_h.Slice.Events.Entry(EventTypes.WorkflowResumeRequested, intent,
            WorkflowResumeKeys.Intent(run.Id, WorkflowResumeHarness.AskNode, item: null, qSeq)), grant, Token)).Value;

        // Reconciler stops attempt 1 while card is hands-off
        var stopped = await _h.CreateReconciler().Reconcile(Token);
        Assert.Equal(new WorkflowResumeReconcileSummary(Resumed: 0, AlreadyDelivered: 0, Stopped: 1, Deferred: 0), stopped.Value);
        Assert.Empty(_h.Answerer.Answers);

        // Owner unpauses card (v3) and retries with current card version -> claims attempt 2 and delivers once!
        await _h.SeedCardAndWorktree(handsOff: false, version: 3, branch: "feat/deploy-fix");
        var retried = await _h.CreateService().Handle(
            new ResumeWorkflowRequest(run.Id, WorkflowResumeHarness.AskNode, Text: null, Choice: "ship", qSeq,
                Card: WorkflowResumeHarness.Card, ExpectedCardVersion: 3), Token);

        Assert.True(retried.IsSuccess, retried.IsError ? retried.Error.ToString() : null);
        _ = Assert.Single(_h.Answerer.Answers);
        _ = Assert.Single(_h.Slice.Store.Events, e => string.Equals(e.Envelope.Type, EventTypes.WorkflowAnswered, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Implicit_board_pipeline_trigger_card_id_enforces_paused_card_guard()
    {
        var trigger = $"{{\"kind\":\"manual\",\"payload\":{{\"cardId\":\"{WorkflowResumeHarness.Card.Value}\"}}}}";
        var (_, run, qSeq) = await _h.SeedWaitingRun(Token, triggerJson: trigger);
        await _h.SeedCardAndWorktree(handsOff: true, version: 2);

        // Caller omits explicit Card, but BoardPipeline trigger binds run to the paused card -> must refuse!
        var refused = await _h.CreateService().Handle(
            new ResumeWorkflowRequest(run.Id, WorkflowResumeHarness.AskNode, Text: null, Choice: "ship", qSeq), Token);

        Assert.Equal(SindriErrors.GraphResumeCardPaused.Code, refused.Error.Code);
        Assert.Empty(_h.Answerer.Answers);
    }

    [Fact]
    public async Task Reconciler_defers_without_stopping_when_views_are_rebuilding_or_stalled()
    {
        var (grant, run, qSeq) = await _h.SeedWaitingRun(Token);
        var intent = new WorkflowResumeIntentPayload(run.Id, WorkflowResumeHarness.AskNode, qSeq,
            Text: null, Choice: "ship", _h.OwnerCallerContext.Actor,
            WorkflowResumeKeys.DeliveryKey(run.Id, WorkflowResumeHarness.AskNode, item: null, qSeq))
        {
            Card = WorkflowResumeHarness.Card,
        };
        _ = (await _h.Slice.Store.Append(_h.Slice.Events.Entry(EventTypes.WorkflowResumeRequested, intent,
            WorkflowResumeKeys.Intent(run.Id, WorkflowResumeHarness.AskNode, item: null, qSeq)), grant, Token)).Value;

        var rebuilding = new StubProjectorStatus(new ViewsStatus(0, 10, ProjectedAt: null, Rebuilding: true, Stalled: false, StalledAt: null, StalledType: null));
        var pass = await _h.CreateReconciler(projector: rebuilding).Reconcile(Token);

        Assert.True(pass.IsSuccess);
        Assert.Equal(new WorkflowResumeReconcileSummary(Resumed: 0, AlreadyDelivered: 0, Stopped: 0, Deferred: 1), pass.Value);
        Assert.Empty(_h.Answerer.Answers);
        Assert.DoesNotContain(_h.Slice.Store.Events, e => string.Equals(e.Envelope.Type, EventTypes.WorkflowResumeStopped, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Delivery_gate_releases_and_disposes_entries_with_zero_leaked_keys()
    {
        var gate = new WorkflowResumeDeliveryGate();
        using (var first = await gate.Acquire("k1", Token))
        {
            Assert.Equal(1, gate.ActiveCount);
            Assert.Null(gate.TryAcquire("k1"));
            using var cts = new CancellationTokenSource();
            await cts.CancelAsync();
            _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await gate.Acquire("k1", cts.Token));
        }

        Assert.Equal(0, gate.ActiveCount);
    }

    [Fact]
    public async Task Missing_run_settles_as_stopped_instead_of_deferring_forever()
    {
        var grant = await _h.Slice.HoldLease();
        var missingRun = WorkflowRunId.From("oncall-deploy@1:99");
        var intent = new WorkflowResumeIntentPayload(missingRun, WorkflowResumeHarness.AskNode, QuestionSequence: 1,
            Text: null, Choice: "ship", _h.OwnerCallerContext.Actor,
            WorkflowResumeKeys.DeliveryKey(missingRun, WorkflowResumeHarness.AskNode, item: null, 1));
        _ = (await _h.Slice.Store.Append(_h.Slice.Events.Entry(EventTypes.WorkflowResumeRequested, intent,
            WorkflowResumeKeys.Intent(missingRun, WorkflowResumeHarness.AskNode, item: null, 1)), grant, Token)).Value;

        var pass = await _h.CreateReconciler().Reconcile(Token);

        Assert.True(pass.IsSuccess, pass.IsError ? pass.Error.ToString() : null);
        Assert.Equal(new WorkflowResumeReconcileSummary(Resumed: 0, AlreadyDelivered: 0, Stopped: 1, Deferred: 0), pass.Value);
        Assert.Contains(_h.Slice.Store.Events, e => string.Equals(e.Envelope.Type, EventTypes.WorkflowResumeStopped, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("{\"kind\":\"manual\",\"launchCard\":\"crd-1\"}", null)]
    [InlineData("{\"kind\":\"workflow\",\"parentRun\":\"oncall-deploy@1:1\",\"cardId\":\"crd-1\"}", null)]
    [InlineData("{\"kind\":\"manual\",\"payload\":{\"cardId\":\"crd-1\"}}", "crd-2")]
    public async Task Card_bound_triggers_and_mismatched_explicit_card_are_refused(string triggerJson, string? explicitCard)
    {
        var (_, run, qSeq) = await _h.SeedWaitingRun(Token, triggerJson: triggerJson);
        await _h.SeedCardAndWorktree(handsOff: true, version: 2);

        var card = explicitCard is null ? (BoardCardId?)null : BoardCardId.From(explicitCard);
        var refused = await _h.CreateService().Handle(
            new ResumeWorkflowRequest(run.Id, WorkflowResumeHarness.AskNode, Text: null, Choice: "ship", qSeq, Card: card), Token);

        Assert.Equal(SindriErrors.GraphResumeCardPaused.Code, refused.Error.Code);
        Assert.Empty(_h.Answerer.Answers);
    }

    [Fact]
    public async Task Ledger_cursor_uses_latest_fast_path_when_empty_and_reads_deltas_incrementally()
    {
        var grant = await _h.Slice.HoldLease();
        var counting = new CountingLedgerStore(_h.Slice.Store);
        var store = new WorkflowResumeLedger(counting, _h.Slice.Held, _h.Slice.Events, new RedactingScrubber(Redactor.Default), new WorkflowResumeLedgerCursor());

        Assert.Empty((await store.PendingIntents(Token)).Value);
        Assert.Empty(counting.ReadAfterOffsets);

        var run = WorkflowRunId.From("oncall-deploy@1:7");
        var intent = new WorkflowResumeIntentPayload(run, WorkflowResumeHarness.AskNode, QuestionSequence: 1, Text: null, Choice: "ship", _h.OwnerCallerContext.Actor,
            WorkflowResumeKeys.DeliveryKey(run, WorkflowResumeHarness.AskNode, item: null, 1));
        var appended = (await _h.Slice.Store.Append(_h.Slice.Events.Entry(EventTypes.WorkflowResumeRequested, intent,
            WorkflowResumeKeys.Intent(run, WorkflowResumeHarness.AskNode, item: null, 1)), grant, Token)).Value;

        _ = Assert.Single((await store.PendingIntents(Token)).Value);
        Assert.Equal([0L], counting.ReadAfterOffsets);

        _ = Assert.Single((await store.PendingIntents(Token)).Value);
        Assert.Equal([0L], counting.ReadAfterOffsets);   // head == ScannedTo -> O(1) short-circuit

        _ = (await store.RecordAnswered(intent, "ship", grant, Token)).Value;
        Assert.Empty((await store.PendingIntents(Token)).Value);
        Assert.Equal([0L, appended.Sequence], counting.ReadAfterOffsets);
    }

    [Fact]
    public void Env_workflow_resume_switch_turns_off_only_when_set_to_1()
    {
        Assert.True(new EnvWorkflowResumeSwitch(static k => string.Equals(k, "AW_SINDRI_NO_WORKFLOW_RESUME", StringComparison.Ordinal) ? "1" : null).Off);
        Assert.False(new EnvWorkflowResumeSwitch(static _ => null).Off);
        Assert.False(new EnvWorkflowResumeSwitch(static _ => "0").Off);
        Assert.False(new EnvWorkflowResumeSwitch(static _ => "true").Off);
    }

    private sealed class StubProjectorStatus(ViewsStatus current) : IProjectorStatus
    {
        public ViewsStatus Current => current;

        public ValueTask<Result<Unit>> WaitFor(long sequence, TimeSpan timeout, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<Unit>>(SindriErrors.ViewsRebuilding.With("rebuilding"));
    }

    private sealed class CountingLedgerStore(ILedgerStore inner) : ILedgerStore
    {
        public List<long> ReadAfterOffsets { get; } = [];

        public ValueTask<Result<LedgerAppend>> Append(LedgerEntry entry, LeaseGrant grant, CancellationToken cancellationToken) => inner.Append(entry, grant, cancellationToken);

        public ValueTask<Result<IReadOnlyList<LedgerEvent>>> ReadAfter(long sequence, int max, CancellationToken cancellationToken)
        {
            ReadAfterOffsets.Add(sequence);
            return inner.ReadAfter(sequence, max, cancellationToken);
        }

        public ValueTask<Result<LedgerEvent?>> Latest(string type, CancellationToken cancellationToken) => inner.Latest(type, cancellationToken);

        public ValueTask<Result<LedgerEvent?>> ByKey(string idempotencyKey, CancellationToken cancellationToken) => inner.ByKey(idempotencyKey, cancellationToken);

        public ValueTask<Result<long>> Head(CancellationToken cancellationToken) => inner.Head(cancellationToken);

        public ValueTask<Result<SchemaStatus>> Schema(CancellationToken cancellationToken) => inner.Schema(cancellationToken);
    }
}
