using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Resume;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.WorkflowResume;

/// <summary>
/// Ledger read/write helper for exact-once workflow resume (issue 5252): reads 'workflow.question', claims 'workflow.resume.requested' atomically under the held lease,
/// settles 'workflow.answered' or 'workflow.resume.stopped', and scans pending intents for crash-recovery reconciliation.
/// </summary>
internal sealed class WorkflowResumeLedger(ILedgerStore ledger, HeldLease held, EventFactory events, ITextScrubber scrubber)
{
    private const int PageSize = 500;

    /// <summary>The current lease grant, or SND-API-001 when the control plane does not hold the lease.</summary>
    public Result<LeaseGrant> Lease() =>
        held.Current is { } grant
            ? grant
            : SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");

    /// <summary>Reads the open 'workflow.question' event for <paramref name="run"/>/<paramref name="node"/>/<paramref name="item"/>.</summary>
    public async ValueTask<Result<(long Sequence, WorkflowQuestionPayload Payload)?>> Question(WorkflowRunId run, NodeId node, int? item, CancellationToken cancellationToken)
    {
        var found = await ledger.ByKey(WorkflowResumeKeys.Question(run, node, item), cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        if (found.Value is not { } recorded)
        {
            return ((long, WorkflowQuestionPayload)?)null;
        }

        var payload = events.Payload<WorkflowQuestionPayload>(recorded);
        return payload.IsError ? payload.Error : (recorded.Sequence, payload.Value);
    }

    /// <summary>True when 'workflow.answered' is already recorded for this question.</summary>
    public async ValueTask<Result<bool>> IsAnswered(WorkflowRunId run, NodeId node, int? item, CancellationToken cancellationToken)
    {
        var found = await ledger.ByKey(WorkflowResumeKeys.Answered(run, node, item), cancellationToken).ConfigureAwait(false);
        return found.IsError ? found.Error : found.Value is not null;
    }

    /// <summary>True when 'workflow.resume.stopped' is already recorded for this question version.</summary>
    public async ValueTask<Result<bool>> IsStopped(WorkflowResumeIntentPayload intent, CancellationToken cancellationToken)
    {
        var found = await ledger.ByKey(WorkflowResumeKeys.Stopped(intent.Run, intent.Node, intent.Item, intent.QuestionSequence), cancellationToken).ConfigureAwait(false);
        return found.IsError ? found.Error : found.Value is not null;
    }

    /// <summary>Atomically appends 'workflow.resume.requested' with scrubbed text/choice; returns AlreadyRecorded=true when another client won the race.</summary>
    public ValueTask<Result<LedgerAppend>> ClaimIntent(WorkflowResumeIntentPayload intent, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var scrubbed = intent with
        {
            Text = intent.Text is null ? null : scrubber.Scrub(intent.Text),
            Choice = intent.Choice is null ? null : scrubber.Scrub(intent.Choice),
        };
        var entry = events.Entry(EventTypes.WorkflowResumeRequested, scrubbed, WorkflowResumeKeys.Intent(intent.Run, intent.Node, intent.Item, intent.QuestionSequence));
        return ledger.Append(entry, grant, cancellationToken);
    }

    /// <summary>Records 'workflow.answered' once delivery succeeded (or pre-crash delivery was verified).</summary>
    public ValueTask<Result<LedgerAppend>> RecordAnswered(WorkflowResumeIntentPayload intent, string answer, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var payload = new WorkflowAnsweredPayload(intent.Run, intent.Node, scrubber.Scrub(answer), intent.By) { Item = intent.Item };
        var entry = events.Entry(EventTypes.WorkflowAnswered, payload, WorkflowResumeKeys.Answered(intent.Run, intent.Node, intent.Item));
        return ledger.Append(entry, grant, cancellationToken);
    }

    /// <summary>Records 'workflow.resume.stopped' as terminal settlement when a guard tripped before delivery.</summary>
    public ValueTask<Result<LedgerAppend>> RecordStopped(WorkflowResumeIntentPayload intent, Error error, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var payload = new WorkflowResumeStoppedPayload(intent.Run, intent.Node, intent.QuestionSequence, error.Code, scrubber.Scrub(error.Message), intent.By) { Item = intent.Item };
        var entry = events.Entry(EventTypes.WorkflowResumeStopped, payload, WorkflowResumeKeys.Stopped(intent.Run, intent.Node, intent.Item, intent.QuestionSequence));
        return ledger.Append(entry, grant, cancellationToken);
    }

    /// <summary>Reads all persisted 'workflow.resume.requested' intents that have neither 'workflow.answered' nor 'workflow.resume.stopped' in the ledger, oldest first.</summary>
    public async ValueTask<Result<IReadOnlyList<WorkflowResumeIntentPayload>>> PendingIntents(CancellationToken cancellationToken)
    {
        var state = new PendingScan();
        long cursor = 0;
        while (true)
        {
            var page = await ledger.ReadAfter(cursor, PageSize, cancellationToken).ConfigureAwait(false);
            if (page.IsError)
            {
                return page.Error;
            }

            if (page.Value.Count == 0)
            {
                return state.Unsettled();
            }

            foreach (var recorded in page.Value)
            {
                Fold(recorded, state);
            }

            cursor = page.Value[^1].Sequence;
        }
    }

    private void Fold(LedgerEvent recorded, PendingScan state)
    {
        if (string.Equals(recorded.Envelope.Type, EventTypes.WorkflowResumeRequested, StringComparison.Ordinal))
        {
            var parsed = events.Payload<WorkflowResumeIntentPayload>(recorded);
            if (parsed.IsSuccess)
            {
                state.AddIntent(parsed.Value);
            }

            return;
        }

        if (string.Equals(recorded.Envelope.Type, EventTypes.WorkflowAnswered, StringComparison.Ordinal))
        {
            _ = state.AnsweredKeys.Add(recorded.IdempotencyKey);
        }
        else if (string.Equals(recorded.Envelope.Type, EventTypes.WorkflowResumeStopped, StringComparison.Ordinal))
        {
            _ = state.StoppedKeys.Add(recorded.IdempotencyKey);
        }
    }

    private sealed class PendingScan
    {
        private readonly List<(string AnsweredKey, string StoppedKey, WorkflowResumeIntentPayload Payload)> _intents = [];

        public HashSet<string> AnsweredKeys { get; } = new(StringComparer.Ordinal);

        public HashSet<string> StoppedKeys { get; } = new(StringComparer.Ordinal);

        public void AddIntent(WorkflowResumeIntentPayload p) =>
            _intents.Add((WorkflowResumeKeys.Answered(p.Run, p.Node, p.Item), WorkflowResumeKeys.Stopped(p.Run, p.Node, p.Item, p.QuestionSequence), p));

        public List<WorkflowResumeIntentPayload> Unsettled() =>
            [.. _intents.Where(i => !AnsweredKeys.Contains(i.AnsweredKey) && !StoppedKeys.Contains(i.StoppedKey)).Select(static i => i.Payload)];
    }
}
