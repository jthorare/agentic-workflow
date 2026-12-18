using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Resume;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Features.WorkflowResume;

namespace Aw.Sindri.Tests.WorkflowResume;

/// <summary>Issue #5252: crash-recovery reconciliation between recording resume intent and delivering to the waiting workflow.</summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowResumeReconcilerTests
{
    private readonly WorkflowResumeHarness _h = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Crash_between_intent_and_delivery_reconciles_once_and_replay_is_a_no_op()
    {
        var (grant, run, qSeq) = await _h.SeedWaitingRun(Token);
        await _h.SeedCardAndWorktree(branch: "feat/deploy-fix");
        var intent = new WorkflowResumeIntentPayload(run.Id, WorkflowResumeHarness.AskNode, qSeq,
            Text: null, Choice: "ship", _h.OwnerCallerContext.Actor,
            WorkflowResumeKeys.DeliveryKey(run.Id, WorkflowResumeHarness.AskNode, item: null, qSeq))
        {
            ExpectedAttempt = 1,
            Card = WorkflowResumeHarness.Card,
            ExpectedCardVersion = 1,
            ExpectedBranch = "feat/deploy-fix",
        };
        _ = (await _h.Slice.Store.Append(_h.Slice.Events.Entry(EventTypes.WorkflowResumeRequested, intent,
            WorkflowResumeKeys.Intent(run.Id, WorkflowResumeHarness.AskNode, item: null, qSeq)), grant, Token)).Value;

        // First reconcile pass after restart delivers once and settles workflow.answered
        var first = await _h.CreateReconciler().Reconcile(Token);
        // Replay pass after settlement must do zero work and zero duplicate deliveries
        var replay = await _h.CreateReconciler().Reconcile(Token);

        Assert.True(first.IsSuccess);
        Assert.Equal(new WorkflowResumeReconcileSummary(Resumed: 1, AlreadyDelivered: 0, Stopped: 0, Deferred: 0), first.Value);
        Assert.True(replay.IsSuccess);
        Assert.Equal(new WorkflowResumeReconcileSummary(Resumed: 0, AlreadyDelivered: 0, Stopped: 0, Deferred: 0), replay.Value);
        var delivered = Assert.Single(_h.Answerer.Answers);
        Assert.Equal(intent.DeliveryKey, delivered.DeliveryKey);
        _ = Assert.Single(_h.Slice.Store.Events, e => string.Equals(e.Envelope.Type, EventTypes.WorkflowAnswered, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Crash_after_delivery_before_answered_event_settles_without_a_second_delivery()
    {
        var (grant, run, qSeq) = await _h.SeedWaitingRun(Token);
        var intent = new WorkflowResumeIntentPayload(run.Id, WorkflowResumeHarness.AskNode, qSeq,
            Text: null, Choice: "ship", _h.OwnerCallerContext.Actor,
            WorkflowResumeKeys.DeliveryKey(run.Id, WorkflowResumeHarness.AskNode, item: null, qSeq));
        _ = (await _h.Slice.Store.Append(_h.Slice.Events.Entry(EventTypes.WorkflowResumeRequested, intent,
            WorkflowResumeKeys.Intent(run.Id, WorkflowResumeHarness.AskNode, item: null, qSeq)), grant, Token)).Value;

        // Simulate the workflow already having accepted the pre-crash delivery and completed the ask_owner node
        _ = (await _h.Runs.RecordNodeRun(new NodeRun(run.Id, WorkflowResumeHarness.AskNode, 0, NodeRunStatus.Succeeded,
            Input: null, Output: $"{{\"answer\":\"ship\",\"answeredBy\":\"{_h.OwnerCallerContext.Actor}\"}}",
            Truncated: false, Error: null, Usage: null), Token)).Value;

        var reconciled = await _h.CreateReconciler().Reconcile(Token);

        Assert.True(reconciled.IsSuccess);
        Assert.Equal(new WorkflowResumeReconcileSummary(Resumed: 0, AlreadyDelivered: 1, Stopped: 0, Deferred: 0), reconciled.Value);
        Assert.Empty(_h.Answerer.Answers);   // ZERO duplicate delivery!
        _ = Assert.Single(_h.Slice.Store.Events, e => string.Equals(e.Envelope.Type, EventTypes.WorkflowAnswered, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Transient_engine_outage_leaves_intent_pending_and_reconciles_when_engine_returns()
    {
        var (_, run, qSeq) = await _h.SeedWaitingRun(Token);
        _h.Answerer.Fail = SindriErrors.EngineUnavailable.With("Temporal restarting");

        var live = await _h.CreateService().Handle(
            new ResumeWorkflowRequest(run.Id, WorkflowResumeHarness.AskNode, Text: null, Choice: "ship", qSeq), Token);

        Assert.Equal(SindriErrors.EngineUnavailable.Code, live.Error.Code);
        _ = Assert.Single(_h.Slice.Store.Events, e => string.Equals(e.Envelope.Type, EventTypes.WorkflowResumeRequested, StringComparison.Ordinal));
        Assert.DoesNotContain(_h.Slice.Store.Events, e => string.Equals(e.Envelope.Type, EventTypes.WorkflowAnswered, StringComparison.Ordinal));

        // Engine still down -> reconciler defers cleanly
        var stillDown = await _h.CreateReconciler().Reconcile(Token);
        Assert.Equal(new WorkflowResumeReconcileSummary(Resumed: 0, AlreadyDelivered: 0, Stopped: 0, Deferred: 1), stillDown.Value);

        // Engine returns -> reconciler delivers once and settles
        _h.Answerer.Fail = null;
        var recovered = await _h.CreateReconciler().Reconcile(Token);
        Assert.Equal(new WorkflowResumeReconcileSummary(Resumed: 1, AlreadyDelivered: 0, Stopped: 0, Deferred: 0), recovered.Value);
        _ = Assert.Single(_h.Answerer.Answers);
        _ = Assert.Single(_h.Slice.Store.Events, e => string.Equals(e.Envelope.Type, EventTypes.WorkflowAnswered, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Guard_tripped_while_crashed_stops_cleanly_without_delivering()
    {
        var (grant, run, qSeq) = await _h.SeedWaitingRun(Token);
        await _h.SeedCardAndWorktree(handsOff: false, version: 1, branch: "feat/deploy-fix");
        var intent = new WorkflowResumeIntentPayload(run.Id, WorkflowResumeHarness.AskNode, qSeq,
            Text: null, Choice: "ship", _h.OwnerCallerContext.Actor,
            WorkflowResumeKeys.DeliveryKey(run.Id, WorkflowResumeHarness.AskNode, item: null, qSeq))
        {
            Card = WorkflowResumeHarness.Card,
            ExpectedCardVersion = 1,
            ExpectedBranch = "feat/deploy-fix",
        };
        _ = (await _h.Slice.Store.Append(_h.Slice.Events.Entry(EventTypes.WorkflowResumeRequested, intent,
            WorkflowResumeKeys.Intent(run.Id, WorkflowResumeHarness.AskNode, item: null, qSeq)), grant, Token)).Value;

        // Owner paused the card while the control plane was down
        await _h.SeedCardAndWorktree(handsOff: true, version: 2, branch: "feat/deploy-fix");

        var pass1 = await _h.CreateReconciler().Reconcile(Token);
        var pass2 = await _h.CreateReconciler().Reconcile(Token);

        Assert.Equal(new WorkflowResumeReconcileSummary(Resumed: 0, AlreadyDelivered: 0, Stopped: 1, Deferred: 0), pass1.Value);
        Assert.Equal(new WorkflowResumeReconcileSummary(Resumed: 0, AlreadyDelivered: 0, Stopped: 0, Deferred: 0), pass2.Value);
        Assert.Empty(_h.Answerer.Answers);
        var stopped = Assert.Single(_h.Slice.Store.Events, e => string.Equals(e.Envelope.Type, EventTypes.WorkflowResumeStopped, StringComparison.Ordinal));
        Assert.Contains(SindriErrors.GraphResumeCardPaused.Code, stopped.Envelope.Payload, StringComparison.Ordinal);
        Assert.DoesNotContain(_h.Slice.Store.Events, e => string.Equals(e.Envelope.Type, EventTypes.WorkflowAnswered, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Reconciler_defers_intent_currently_held_by_in_process_delivery_gate()
    {
        var (grant, run, qSeq) = await _h.SeedWaitingRun(Token);
        var intentKey = WorkflowResumeKeys.Intent(run.Id, WorkflowResumeHarness.AskNode, item: null, qSeq);
        var intent = new WorkflowResumeIntentPayload(run.Id, WorkflowResumeHarness.AskNode, qSeq,
            Text: null, Choice: "ship", _h.OwnerCallerContext.Actor,
            WorkflowResumeKeys.DeliveryKey(run.Id, WorkflowResumeHarness.AskNode, item: null, qSeq));
        _ = (await _h.Slice.Store.Append(_h.Slice.Events.Entry(EventTypes.WorkflowResumeRequested, intent, intentKey), grant, Token)).Value;

        using var held = await _h.Gate.Acquire(intentKey, Token);
        var result = await _h.CreateReconciler().Reconcile(Token);

        Assert.Equal(new WorkflowResumeReconcileSummary(Resumed: 0, AlreadyDelivered: 0, Stopped: 0, Deferred: 1), result.Value);
        Assert.Empty(_h.Answerer.Answers);
    }

    [Fact]
    public async Task Reconciler_skips_cleanly_when_switch_is_off()
    {
        var (grant, run, qSeq) = await _h.SeedWaitingRun(Token);
        var intent = new WorkflowResumeIntentPayload(run.Id, WorkflowResumeHarness.AskNode, qSeq,
            Text: null, Choice: "ship", _h.OwnerCallerContext.Actor,
            WorkflowResumeKeys.DeliveryKey(run.Id, WorkflowResumeHarness.AskNode, item: null, qSeq));
        _ = (await _h.Slice.Store.Append(_h.Slice.Events.Entry(EventTypes.WorkflowResumeRequested, intent,
            WorkflowResumeKeys.Intent(run.Id, WorkflowResumeHarness.AskNode, item: null, qSeq)), grant, Token)).Value;
        _h.Switch.Off = true;

        var result = await _h.CreateReconciler().Reconcile(Token);

        Assert.Equal(new WorkflowResumeReconcileSummary(Resumed: 0, AlreadyDelivered: 0, Stopped: 0, Deferred: 0), result.Value);
        Assert.Empty(_h.Answerer.Answers);
    }
}
