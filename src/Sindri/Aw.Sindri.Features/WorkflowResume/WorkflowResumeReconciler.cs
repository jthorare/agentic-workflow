using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Resume;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Lease;

namespace Aw.Sindri.Features.WorkflowResume;

/// <summary>
/// Reconciles persisted 'workflow.resume.requested' intents that have neither 'workflow.answered' nor 'workflow.resume.stopped' (issue 5252).
/// Handles crash-before-delivery (deliver once + settle), crash-after-delivery-before-answered (detect completed node + settle with zero duplicate delivery),
/// transient engine outages (defer), and guard trips while crashed (record 'workflow.resume.stopped' with zero delivery).
/// </summary>
internal sealed class WorkflowResumeReconciler(
    WorkflowResumeGuards guards,
    WorkflowResumeLedger store,
    IGraphRunAnswerer answerer,
    IWorkflowResumeSwitch resumeSwitch,
    WorkflowResumeDeliveryGate gate,
    HeldLease held) : IWorkflowResumeReconciler
{
    public async ValueTask<Result<WorkflowResumeReconcileSummary>> Reconcile(CancellationToken cancellationToken)
    {
        if (resumeSwitch.Off || held.Current is not { } grant)
        {
            return new WorkflowResumeReconcileSummary(Resumed: 0, AlreadyDelivered: 0, Stopped: 0, Deferred: 0);
        }

        var pending = await store.PendingIntents(cancellationToken).ConfigureAwait(false);
        if (pending.IsError)
        {
            return pending.Error;
        }

        var counts = new Counters();
        foreach (var intent in pending.Value)
        {
            var outcome = await ReconcileOne(intent, grant, cancellationToken).ConfigureAwait(false);
            if (outcome.IsError)
            {
                return outcome.Error;
            }

            counts.Add(outcome.Value);
        }

        return counts.Build();
    }

    private enum Outcome
    {
        Skipped = 0,
        Resumed = 1,
        AlreadyDelivered = 2,
        Stopped = 3,
        Deferred = 4,
    }

    private sealed class Counters
    {
        private int _resumed;
        private int _alreadyDelivered;
        private int _stopped;
        private int _deferred;

        public void Add(Outcome outcome)
        {
            switch (outcome)
            {
                case Outcome.Resumed: _resumed++; break;
                case Outcome.AlreadyDelivered: _alreadyDelivered++; break;
                case Outcome.Stopped: _stopped++; break;
                case Outcome.Deferred: _deferred++; break;
                case Outcome.Skipped:
                default:
                    break;
            }
        }

        public WorkflowResumeReconcileSummary Build() => new(_resumed, _alreadyDelivered, _stopped, _deferred);
    }

    private async ValueTask<Result<Outcome>> ReconcileOne(WorkflowResumeIntentPayload intent, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var key = WorkflowResumeKeys.Intent(intent.Run, intent.Node, intent.Item, intent.QuestionSequence);
        using var owned = gate.TryAcquire(key);
        if (owned is null)
        {
            return Outcome.Deferred;   // live Phase 2 delivery is actively running in this process
        }

        if (await AlreadySettled(intent, cancellationToken).ConfigureAwait(false) is var settled && (settled.IsError || settled.Value))
        {
            return settled.IsError ? settled.Error : Outcome.Skipped;
        }

        var preCheck = await CheckPreCrashSettlement(intent, grant, cancellationToken).ConfigureAwait(false);
        if (preCheck.IsError || preCheck.Value != Outcome.Skipped)
        {
            return preCheck;
        }

        return await GuardAndDeliver(intent, grant, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<bool>> AlreadySettled(WorkflowResumeIntentPayload intent, CancellationToken cancellationToken)
    {
        var answered = await store.IsAnswered(intent.Run, intent.Node, intent.Item, cancellationToken).ConfigureAwait(false);
        if (answered.IsError || answered.Value)
        {
            return answered;
        }

        return await store.IsStopped(intent, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<Outcome>> CheckPreCrashSettlement(WorkflowResumeIntentPayload intent, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var nodeState = await guards.InspectNodeSettlement(intent.Run, intent.Node, intent.Item, intent.By, cancellationToken).ConfigureAwait(false);
        if (nodeState.IsError)
        {
            return nodeState.Error;
        }

        if (nodeState.Value == WorkflowResumeGuards.NodeSettlement.AlreadyDelivered)
        {
            var answer = intent.Text ?? intent.Choice ?? string.Empty;
            var recorded = await store.RecordAnswered(intent, answer, grant, cancellationToken).ConfigureAwait(false);
            return recorded.IsError ? recorded.Error : Outcome.AlreadyDelivered;
        }

        if (nodeState.Value == WorkflowResumeGuards.NodeSettlement.TimedOut)
        {
            var expired = SindriErrors.GraphQuestionExpired.With($"question at '{intent.Node.Value}' of run '{intent.Run.Value}' timed out before delivery; prior evidence was preserved");
            var recorded = await store.RecordStopped(intent, expired, grant, cancellationToken).ConfigureAwait(false);
            return recorded.IsError ? recorded.Error : Outcome.Stopped;
        }

        return Outcome.Skipped;
    }

    private async ValueTask<Result<Outcome>> GuardAndDeliver(WorkflowResumeIntentPayload intent, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var checkedGuard = await guards.Check(WorkflowResumeTarget.From(intent), cancellationToken).ConfigureAwait(false);
        if (checkedGuard.IsError)
        {
            var stopped = await store.RecordStopped(intent, checkedGuard.Error, grant, cancellationToken).ConfigureAwait(false);
            return stopped.IsError ? stopped.Error : Outcome.Stopped;
        }

        var answerText = intent.Text ?? intent.Choice ?? string.Empty;
        var graphAnswer = new GraphAnswer(intent.Run, intent.Node, intent.Text, intent.Choice, intent.By)
        {
            Item = intent.Item,
            BatchWorkflow = intent.BatchWorkflow ?? checkedGuard.Value.BatchWorkflow,
            DeliveryKey = intent.DeliveryKey,
        };
        var delivered = await answerer.Answer(graphAnswer, cancellationToken).ConfigureAwait(false);
        if (delivered.IsSuccess)
        {
            var recorded = await store.RecordAnswered(intent, answerText, grant, cancellationToken).ConfigureAwait(false);
            return recorded.IsError ? recorded.Error : Outcome.Resumed;
        }

        return await SettleFailedDelivery(intent, answerText, delivered.Error, grant, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<Outcome>> SettleFailedDelivery(WorkflowResumeIntentPayload intent, string answerText, Error failure, LeaseGrant grant, CancellationToken cancellationToken)
    {
        if (string.Equals(failure.Code, SindriErrors.EngineUnavailable.Code, StringComparison.Ordinal)
            || string.Equals(failure.Code, SindriErrors.ApiTimeout.Code, StringComparison.Ordinal))
        {
            return Outcome.Deferred;
        }

        var nodeState = await guards.InspectNodeSettlement(intent.Run, intent.Node, intent.Item, intent.By, cancellationToken).ConfigureAwait(false);
        if (nodeState.IsSuccess && nodeState.Value == WorkflowResumeGuards.NodeSettlement.AlreadyDelivered)
        {
            var recorded = await store.RecordAnswered(intent, answerText, grant, cancellationToken).ConfigureAwait(false);
            return recorded.IsError ? recorded.Error : Outcome.AlreadyDelivered;
        }

        var stopped = await store.RecordStopped(intent, failure, grant, cancellationToken).ConfigureAwait(false);
        return stopped.IsError ? stopped.Error : Outcome.Stopped;
    }
}
