using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Resume;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.WorkflowResume;

/// <summary>
/// Reconciles persisted 'workflow.resume.requested' intents that have neither 'workflow.answered' nor 'workflow.resume.stopped' (issue 5252).
/// Waits for projector catch-up before checking board/worktree guards, re-checks the held lease on every intent, isolates per-intent failures,
/// and delegates Phase 2 delivery + settlement to <see cref="WorkflowResumeDeliverer"/>.
/// </summary>
internal sealed class WorkflowResumeReconciler(
    WorkflowResumeGuards guards,
    WorkflowResumeLedger store,
    WorkflowResumeDeliverer deliverer,
    IWorkflowResumeSwitch resumeSwitch,
    WorkflowResumeDeliveryGate gate,
    IProjectorStatus? views = null) : IWorkflowResumeReconciler
{
    public async ValueTask<Result<WorkflowResumeReconcileSummary>> Reconcile(CancellationToken cancellationToken)
    {
        if (resumeSwitch.Off || store.Lease().IsError)
        {
            return new WorkflowResumeReconcileSummary(Resumed: 0, AlreadyDelivered: 0, Stopped: 0, Deferred: 0);
        }

        var pending = await store.PendingIntents(cancellationToken).ConfigureAwait(false);
        if (pending.IsError)
        {
            return pending.Error;
        }

        if (pending.Value.Count == 0)
        {
            return new WorkflowResumeReconcileSummary(Resumed: 0, AlreadyDelivered: 0, Stopped: 0, Deferred: 0);
        }

        if (views is not null && (await store.WaitForViews(views, cancellationToken).ConfigureAwait(false)).IsError)
        {
            return new WorkflowResumeReconcileSummary(Resumed: 0, AlreadyDelivered: 0, Stopped: 0, Deferred: pending.Value.Count);
        }

        return await ReconcileBatch(pending.Value, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<WorkflowResumeReconcileSummary>> ReconcileBatch(IReadOnlyList<WorkflowResumeIntentPayload> intents, CancellationToken cancellationToken)
    {
        var counts = new Counters();
        foreach (var intent in intents)
        {
            var lease = store.Lease();
            if (lease.IsError)
            {
                counts.Add(Outcome.Deferred);
                break;
            }

            var outcome = await ReconcileOne(intent, lease.Value, cancellationToken).ConfigureAwait(false);
            if (outcome.IsError)
            {
                if (IsHostLevelStop(outcome.Error))
                {
                    return outcome.Error;
                }

                counts.Add(Outcome.Deferred);
                continue;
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
        var gateKey = WorkflowResumeKeys.Intent(intent.Run, intent.Node, intent.Item, intent.QuestionSequence);
        using var owned = gate.TryAcquire(gateKey);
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
        var inspected = await guards.InspectNodeSettlement(intent.Run, intent.Node, intent.Item, intent.By, cancellationToken).ConfigureAwait(false);
        if (inspected.IsError)
        {
            return inspected.Error;
        }

        if (inspected.Value.State == WorkflowResumeGuards.NodeSettlement.AlreadyDelivered)
        {
            var (_, _, normalizedAnswer) = WorkflowResumeDeliverer.NormalizeAnswer(intent.Text, intent.Choice);
            var answer = string.IsNullOrWhiteSpace(inspected.Value.DeliveredAnswer) ? normalizedAnswer : inspected.Value.DeliveredAnswer;
            var recorded = await store.RecordAnswered(intent, answer, grant, CancellationToken.None).ConfigureAwait(false);
            return recorded.IsError ? recorded.Error : Outcome.AlreadyDelivered;
        }

        if (inspected.Value.State == WorkflowResumeGuards.NodeSettlement.TimedOut)
        {
            var expired = SindriErrors.GraphQuestionExpired.With($"question at '{intent.Node.Value}' of run '{intent.Run.Value}' timed out before delivery; prior evidence was preserved");
            var recorded = await store.RecordStopped(intent, expired, grant, cancellationToken).ConfigureAwait(false);
            return recorded.IsError ? recorded.Error : Outcome.Stopped;
        }

        return Outcome.Skipped;
    }

    private async ValueTask<Result<Outcome>> GuardAndDeliver(WorkflowResumeIntentPayload intent, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var (text, choice, _) = WorkflowResumeDeliverer.NormalizeAnswer(intent.Text, intent.Choice);
        var target = WorkflowResumeTarget.From(intent) with { Text = text, Choice = choice };
        var checkedGuard = await guards.Check(target, cancellationToken).ConfigureAwait(false);
        if (checkedGuard.IsError)
        {
            if (!WorkflowResumeGuards.IsTerminalGuardError(checkedGuard.Error))
            {
                return Outcome.Deferred;   // transient storage/view error: keep intent pending
            }

            var stopped = await store.RecordStopped(intent, checkedGuard.Error, grant, cancellationToken).ConfigureAwait(false);
            return stopped.IsError ? stopped.Error : Outcome.Stopped;
        }

        var work = new WorkflowResumeDeliverer.DeliveryWork(intent, text, choice, intent.BatchWorkflow ?? checkedGuard.Value.BatchWorkflow);
        var delivered = await deliverer.DeliverAndSettle(work, grant, cancellationToken).ConfigureAwait(false);
        if (delivered.IsError)
        {
            return delivered.Error;
        }

        return delivered.Value.Outcome switch
        {
            WorkflowResumeDeliverer.DeliveryOutcome.Resumed => Outcome.Resumed,
            WorkflowResumeDeliverer.DeliveryOutcome.AlreadyDelivered => Outcome.AlreadyDelivered,
            WorkflowResumeDeliverer.DeliveryOutcome.Stopped => Outcome.Stopped,
            WorkflowResumeDeliverer.DeliveryOutcome.Deferred => Outcome.Deferred,
            _ => Outcome.Deferred,
        };
    }

    private static bool IsHostLevelStop(Error error) =>
        string.Equals(error.Code, SindriErrors.LeaseStale.Code, StringComparison.Ordinal)
        || string.Equals(error.Code, SindriErrors.NotRunning.Code, StringComparison.Ordinal);
}
