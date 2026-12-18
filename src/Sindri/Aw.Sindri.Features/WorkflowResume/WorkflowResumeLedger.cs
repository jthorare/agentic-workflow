using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Resume;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.WorkflowResume;

/// <summary>
/// Ledger read/write helper for exact-once workflow resume (issue 5252): reads 'workflow.question', claims 'workflow.resume.requested' atomically under the held lease,
/// settles 'workflow.answered' or 'workflow.resume.stopped', and tracks pending intents incrementally via <see cref="WorkflowResumeLedgerCursor"/>.
/// </summary>
internal sealed class WorkflowResumeLedger(ILedgerStore ledger, HeldLease held, EventFactory events, ITextScrubber scrubber, WorkflowResumeLedgerCursor? cursor = null)
{
    private const int PageSize = 500;
    private const int MaxClaimAttempts = 100;

    private readonly WorkflowResumeLedgerCursor _cursor = cursor ?? new WorkflowResumeLedgerCursor();

    /// <summary>The current lease grant, or SND-API-001 when the control plane does not hold the lease.</summary>
    public Result<LeaseGrant> Lease() =>
        held.Current is { } grant
            ? grant
            : SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");

    /// <summary>Waits for views to reach the ledger head before evaluating board/worktree guards.</summary>
    public ValueTask<Result<Unit>> WaitForViews(IProjectorStatus views, CancellationToken cancellationToken) =>
        ViewsReady.Wait(views, ledger, "the resume was deferred until views catch up", cancellationToken);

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

    /// <summary>True when 'workflow.resume.stopped' is already recorded for this intent's claim attempt.</summary>
    public async ValueTask<Result<bool>> IsStopped(WorkflowResumeIntentPayload intent, CancellationToken cancellationToken)
    {
        var found = await ledger.ByKey(WorkflowResumeKeys.Stopped(intent.Run, intent.Node, intent.Item, intent.QuestionSequence, intent.ClaimAttempt ?? 1), cancellationToken).ConfigureAwait(false);
        return found.IsError ? found.Error : found.Value is not null;
    }

    /// <summary>
    /// Finds the next available claim attempt slot for one question version.
    /// Returns AlreadyClaimed=true if an unsettled intent already exists (active race or pending recovery); advances past attempts that cleanly recorded 'workflow.resume.stopped'.
    /// </summary>
    public async ValueTask<Result<(int Attempt, bool AlreadyClaimed)>> NextAttempt(WorkflowRunId run, NodeId node, int? item, long questionSequence, CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= MaxClaimAttempts; attempt++)
        {
            var intent = await ledger.ByKey(WorkflowResumeKeys.Intent(run, node, item, questionSequence, attempt), cancellationToken).ConfigureAwait(false);
            if (intent.IsError)
            {
                return intent.Error;
            }

            if (intent.Value is null)
            {
                return (attempt, false);
            }

            var stopped = await ledger.ByKey(WorkflowResumeKeys.Stopped(run, node, item, questionSequence, attempt), cancellationToken).ConfigureAwait(false);
            if (stopped.IsError)
            {
                return stopped.Error;
            }

            if (stopped.Value is null)
            {
                return (attempt, true);
            }
        }

        return SindriErrors.GraphResumeAlreadyClaimed.With($"too many stopped resume attempts for '{node.Value}' of run '{run.Value}'");
    }

    /// <summary>Atomically appends 'workflow.resume.requested' with scrubbed text/choice; returns AlreadyRecorded=true when another client won the race.</summary>
    public ValueTask<Result<LedgerAppend>> ClaimIntent(WorkflowResumeIntentPayload intent, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var scrubbed = intent with
        {
            Text = intent.Text is null ? null : scrubber.Scrub(intent.Text),
            Choice = intent.Choice is null ? null : scrubber.Scrub(intent.Choice),
        };
        var key = WorkflowResumeKeys.Intent(intent.Run, intent.Node, intent.Item, intent.QuestionSequence, intent.ClaimAttempt ?? 1);
        var entry = events.Entry(EventTypes.WorkflowResumeRequested, scrubbed, key);
        return ledger.Append(entry, grant, cancellationToken);
    }

    /// <summary>Records 'workflow.answered' once delivery succeeded (or pre-crash delivery was verified).</summary>
    public ValueTask<Result<LedgerAppend>> RecordAnswered(WorkflowResumeIntentPayload intent, string answer, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var payload = new WorkflowAnsweredPayload(intent.Run, intent.Node, scrubber.Scrub(answer), intent.By) { Item = intent.Item };
        var entry = events.Entry(EventTypes.WorkflowAnswered, payload, WorkflowResumeKeys.Answered(intent.Run, intent.Node, intent.Item));
        return ledger.Append(entry, grant, cancellationToken);
    }

    /// <summary>Records 'workflow.resume.stopped' as terminal settlement for this intent attempt when a deterministic guard tripped before delivery.</summary>
    public ValueTask<Result<LedgerAppend>> RecordStopped(WorkflowResumeIntentPayload intent, Error error, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var payload = new WorkflowResumeStoppedPayload(intent.Run, intent.Node, intent.QuestionSequence, error.Code, scrubber.Scrub(error.Message), intent.By) { Item = intent.Item };
        var key = WorkflowResumeKeys.Stopped(intent.Run, intent.Node, intent.Item, intent.QuestionSequence, intent.ClaimAttempt ?? 1);
        var entry = events.Entry(EventTypes.WorkflowResumeStopped, payload, key);
        return ledger.Append(entry, grant, cancellationToken);
    }

    /// <summary>
    /// Reads all persisted 'workflow.resume.requested' intents that have neither 'workflow.answered' nor 'workflow.resume.stopped' in the ledger, oldest first.
    /// Uses an O(1) <see cref="ILedgerStore.Latest"/> fast-path when no intent has ever been recorded, and incremental delta reads after initialization.
    /// </summary>
    public async ValueTask<Result<IReadOnlyList<WorkflowResumeIntentPayload>>> PendingIntents(CancellationToken cancellationToken)
    {
        var headResult = await ledger.Head(cancellationToken).ConfigureAwait(false);
        if (headResult.IsError)
        {
            return headResult.Error;
        }

        var head = headResult.Value;
        var snap = _cursor.Read();
        if (snap.Initialized && head < snap.ScannedTo)
        {
            _cursor.Reset();
            snap = _cursor.Read();
        }

        if (snap.Initialized && head == snap.ScannedTo)
        {
            return Results.Success(snap.Pending);
        }

        if (!snap.Initialized)
        {
            var latest = await ledger.Latest(EventTypes.WorkflowResumeRequested, cancellationToken).ConfigureAwait(false);
            if (latest.IsError)
            {
                return latest.Error;
            }

            if (latest.Value is null)
            {
                _cursor.MarkEmptyAt(head);
                return Results.Success<IReadOnlyList<WorkflowResumeIntentPayload>>([]);
            }
        }

        return await AdvanceCursor(snap.ScannedTo, head, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<IReadOnlyList<WorkflowResumeIntentPayload>>> AdvanceCursor(long fromSequence, long targetHead, CancellationToken cancellationToken)
    {
        var position = fromSequence;
        var current = _cursor.Read().Pending;
        while (position < targetHead)
        {
            var page = await ledger.ReadAfter(position, PageSize, cancellationToken).ConfigureAwait(false);
            if (page.IsError)
            {
                return page.Error;
            }

            if (page.Value.Count == 0)
            {
                current = _cursor.ApplyDelta(targetHead, [], events);
                break;
            }

            position = page.Value[^1].Sequence;
            current = _cursor.ApplyDelta(position, page.Value, events);
        }

        return Results.Success(current);
    }
}
