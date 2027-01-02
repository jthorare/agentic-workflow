using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>
/// The card side of the starter (boards spec REQ-9): a launch of a run bound to a board card happens with the card's lock held and only while the card is not hands-off, for a
/// trigger's first launch and for a queued run's later one.
/// </summary>
internal sealed partial class GraphRunStarter
{
    /// <summary>What a start became once it was let through.</summary>
    /// <param name="Answer">What the trigger's caller gets.</param>
    /// <param name="Freed">True when the run was recorded and then ended as failed, so the workflow's next queued run may have its turn.</param>
    private sealed record Attempt(Result<GraphStart> Answer, bool Freed);

    private async ValueTask<Result<T>> WithCard<T>(string trigger, Func<BoardCardRow?, CancellationToken, ValueTask<Result<T>>> act, CancellationToken cancellationToken) =>
        _cards is not null && CardBoundRun.CardOf(trigger) is { } card
            ? await _cards.Automated(card, (row, ct) => act(row, ct), cancellationToken).ConfigureAwait(false)
            : await act(null, cancellationToken).ConfigureAwait(false);

    /// <summary>Launches a run that just left the queue. Its card may have left the column it waited in, or turned hands-off after the run was queued (the owner's cancel can lose the race to the promotion), so it is checked again.</summary>
    /// <returns>True: launched. False: the run ended (failed, or cancelled because of its card) and the next queued run may have the turn. An error: the run is back in the queue, or its row could not be written.</returns>
    private async ValueTask<Result<bool>> LaunchPromoted(WorkflowRun run, CancellationToken cancellationToken)
    {
        var enteredLaunch = false;
        try
        {
            // the outer result is the card's answer, the inner one the launch's
            var waitedIn = BoardRunOrigin.EnteredColumn(run.Trigger);
            var asked = await WithCard(run.Trigger, async ValueTask<Result<Result<bool>>> (card, ct) =>
            {
                if (card is not null && waitedIn is not null && (card.Archived || !string.Equals(card.Column, waitedIn, StringComparison.OrdinalIgnoreCase)))
                {
                    return SindriErrors.CardConflict.With($"the card left '{waitedIn}' before the run's turn");
                }

                if (waitedIn is not null && _rules is not null)
                {
                    var refused = await _rules.Refuse(run, ct).ConfigureAwait(false);
                    if (refused.IsError || refused.Value)
                    {
                        return refused.IsError ? refused.Error : SindriErrors.CardConflict.With("the column's rule was paused or changed before the run's turn");
                    }
                }

                enteredLaunch = true;
                return Results.Success(await Launch(run, fromQueue: true, ct).ConfigureAwait(false));
            }, cancellationToken).ConfigureAwait(false);
            return await SettlePromoted(run, asked, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!enteredLaunch)
        {
            // why: Promote already moved the row to Running; cancelling while waiting for the card lock or views must return it to Queued so the workflow queue is not stranded
            await Requeue(run.Id).ConfigureAwait(false);
            throw;
        }
        finally
        {
            // why: Launch forgets the run itself; one the card refused or cancelled never got there
            _ = _launching.TryRemove(run.Id.Value, out _);
        }
    }

    private async ValueTask<Result<bool>> SettlePromoted(WorkflowRun run, Result<Result<bool>> asked, CancellationToken cancellationToken)
    {
        if (asked.IsSuccess)
        {
            var launched = asked.Value;
            return launched.IsError && Unreachable(launched.Error) ? launched.Error : launched.IsSuccess;
        }

        if (Refused(asked.Error))
        {
            return await EndRefused(run, asked.Error, cancellationToken).ConfigureAwait(false);
        }

        // why: the card could not be read (the views are behind, the store is busy), so nothing is decided: the run keeps its place in the queue and the sweep tries again
        await Requeue(run.Id).ConfigureAwait(false);
        return asked.Error;
    }

    // why: a promoted run returning to the queue already committed Running; requeueing passes CancellationToken.None so an expiring or cancelled caller token cannot strand it
    private async ValueTask Requeue(WorkflowRunId id)
    {
        var requeued = await _runs.SetStatus(id, WorkflowRunStatus.Queued, outputs: null, error: null, CancellationToken.None).ConfigureAwait(false);
        if (requeued.IsError)
        {
            RequeueFailed(_logger, id.Value, requeued.Error.Message);
        }
    }

    private static bool Refused(Error error) =>
        string.Equals(error.Code, SindriErrors.CardHandsOff.Code, StringComparison.Ordinal) || string.Equals(error.Code, SindriErrors.CardNotFound.Code, StringComparison.Ordinal)
        || string.Equals(error.Code, SindriErrors.CardConflict.Code, StringComparison.Ordinal);

    // the queued run ends as cancelled, under the event key every other cancel uses, so a run cancelled twice has one event
    private async ValueTask<Result<bool>> EndRefused(WorkflowRun run, Error why, CancellationToken cancellationToken)
    {
        var reason = $"{why.Code}: {why.Message}";
        var ended = await _runs.SetStatus(run.Id, WorkflowRunStatus.Cancelled, outputs: null, reason, cancellationToken).ConfigureAwait(false);
        if (ended.IsError)
        {
            return ended.Error;
        }

        if (ended.Value.Status == WorkflowRunStatus.Cancelled)
        {
            try
            {
                await _mirror.Append(EventTypes.WorkflowRunCancelled, new WorkflowRunCancelledPayload(run.Id, _mirror.Clean(reason), GraphMirror.By, run.Mode),
                    $"{EventTypes.WorkflowRunCancelled}:{run.Id.Value}", ended.Value.ItemId?.Value, cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException e)   // boundary: GraphMirror throws when the lease is gone or the append fails; the run is already Cancelled, so say so in the log
            {
                LedgerMissed(_logger, run.Id.Value, e.Message);
            }
        }

        return false;
    }
}
