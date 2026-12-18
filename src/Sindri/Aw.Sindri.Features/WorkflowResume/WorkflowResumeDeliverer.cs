using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Lease;

namespace Aw.Sindri.Features.WorkflowResume;

/// <summary>
/// Shared Phase 2 delivery and settlement helper used by both <see cref="ResumeWorkflowService"/> and <see cref="WorkflowResumeReconciler"/> (issue 5252):
/// normalizes text/choice, verifies the lease is still held right before calling Temporal, settles 'workflow.answered' on delivery or pre-crash completion,
/// defers on transient engine/storage failures, and records 'workflow.resume.stopped' on terminal delivery failures without swallowing ledger write errors.
/// </summary>
internal sealed class WorkflowResumeDeliverer(
    WorkflowResumeGuards guards,
    WorkflowResumeLedger store,
    IGraphRunAnswerer answerer)
{
    internal enum DeliveryOutcome
    {
        Resumed = 0,
        AlreadyDelivered = 1,
        Deferred = 2,
        Stopped = 3,
    }

    internal sealed record DeliveryWork(WorkflowResumeIntentPayload Intent, string? Text, string? Choice, string? BatchWorkflow);

    internal sealed record DeliveryResult(DeliveryOutcome Outcome, string? Answer, Error? Error);

    /// <summary>True when <paramref name="error"/> is a transient delivery outage that should leave the intent pending for reconciliation.</summary>
    public static bool IsTransientDeliveryError(Error error) =>
        string.Equals(error.Code, SindriErrors.EngineUnavailable.Code, StringComparison.Ordinal)
        || string.Equals(error.Code, SindriErrors.ApiTimeout.Code, StringComparison.Ordinal);

    /// <summary>Normalizes whitespace-only text/choice strings to null so Temporal and ledger settlement never pick an empty string over a choice.</summary>
    public static (string? Text, string? Choice, string Answer) NormalizeAnswer(string? text, string? choice)
    {
        var cleanText = string.IsNullOrWhiteSpace(text) ? null : text;
        var cleanChoice = string.IsNullOrWhiteSpace(choice) ? null : choice;
        return (cleanText, cleanChoice, cleanText ?? cleanChoice ?? string.Empty);
    }

    /// <summary>Re-checks the lease, delivers <paramref name="work"/> with its deterministic <see cref="GraphAnswer.DeliveryKey"/>, and settles the ledger.</summary>
    public async ValueTask<Result<DeliveryResult>> DeliverAndSettle(
        DeliveryWork work,
        LeaseGrant expectedGrant,
        CancellationToken cancellationToken)
    {
        var intent = work.Intent;
        var currentLease = store.Lease();
        if (currentLease.IsError || currentLease.Value.Epoch != expectedGrant.Epoch)
        {
            return currentLease.IsError
                ? currentLease.Error
                : SindriErrors.LeaseStale.With("lease epoch changed before workflow delivery; nothing was sent");
        }

        var (text, choice, answerText) = NormalizeAnswer(work.Text, work.Choice);
        var graphAnswer = new GraphAnswer(intent.Run, intent.Node, text, choice, intent.By)
        {
            Item = intent.Item,
            BatchWorkflow = work.BatchWorkflow ?? intent.BatchWorkflow,
            DeliveryKey = intent.DeliveryKey,
        };
        var delivered = await answerer.Answer(graphAnswer, cancellationToken).ConfigureAwait(false);
        if (delivered.IsSuccess)
        {
            var settled = await store.RecordAnswered(intent, answerText, currentLease.Value, CancellationToken.None).ConfigureAwait(false);
            return settled.IsError
                ? SindriErrors.ServiceFailed.With($"the workflow resumed, but the ledger could not record 'workflow.answered': {settled.Error.Message}")
                : new DeliveryResult(DeliveryOutcome.Resumed, answerText, Error: null);
        }

        return await SettleFailedDelivery(intent, answerText, delivered.Error, currentLease.Value, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<DeliveryResult>> SettleFailedDelivery(
        WorkflowResumeIntentPayload intent,
        string answerText,
        Error failure,
        LeaseGrant grant,
        CancellationToken cancellationToken)
    {
        if (IsTransientDeliveryError(failure))
        {
            return new DeliveryResult(DeliveryOutcome.Deferred, Answer: null, failure);
        }

        var inspected = await guards.InspectNodeSettlement(intent.Run, intent.Node, intent.Item, intent.By, cancellationToken).ConfigureAwait(false);
        if (inspected.IsError)
        {
            return new DeliveryResult(DeliveryOutcome.Deferred, Answer: null, inspected.Error);
        }

        if (inspected.Value.State == WorkflowResumeGuards.NodeSettlement.AlreadyDelivered)
        {
            var actualAnswer = string.IsNullOrWhiteSpace(inspected.Value.DeliveredAnswer) ? answerText : inspected.Value.DeliveredAnswer;
            var recorded = await store.RecordAnswered(intent, actualAnswer, grant, CancellationToken.None).ConfigureAwait(false);
            return recorded.IsError
                ? SindriErrors.ServiceFailed.With($"the workflow had already resumed, but the ledger could not record 'workflow.answered': {recorded.Error.Message}")
                : new DeliveryResult(DeliveryOutcome.AlreadyDelivered, actualAnswer, Error: null);
        }

        var stopped = await store.RecordStopped(intent, failure, grant, cancellationToken).ConfigureAwait(false);
        return stopped.IsError
            ? SindriErrors.ServiceFailed.With($"delivery failed ({failure.Code}) and the ledger could not record 'workflow.resume.stopped': {stopped.Error.Message}")
            : new DeliveryResult(DeliveryOutcome.Stopped, Answer: null, failure);
    }
}
