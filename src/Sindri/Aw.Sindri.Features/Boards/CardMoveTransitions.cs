using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>What a card's move starts, for a person's move and a workflow's (issue 5248). Call it after the card's lock is released: the dispatcher takes that lock itself.</summary>
internal static class CardMoveTransitions
{
    /// <summary>Drops the card's waiting runs and dispatches the 'exit' and 'enter' bindings of the move; a move within one column does nothing.</summary>
    /// <param name="dispatcher">The column-to-workflow bindings, or null for none.</param>
    /// <param name="runs">The card's runs, or null for none.</param>
    /// <param name="move">The move that was written.</param>
    /// <param name="cancellationToken">Cancels the dispatch.</param>
    /// <returns>Unit, or the dispatcher's error.</returns>
    internal static async ValueTask<Result<Unit>> Dispatch(
        IBoardBindingDispatcher? dispatcher, ICardRuns? runs, CardMoveMade move, CancellationToken cancellationToken)
    {
        var (priorColumn, moved, by) = move;
        if (string.Equals(priorColumn, moved.Column, StringComparison.OrdinalIgnoreCase))
        {
            return Unit.Value;
        }

        await DropWaiting(runs, moved.Id, by, cancellationToken).ConfigureAwait(false);
        if (dispatcher is null)
        {
            return Unit.Value;
        }

        var exit = await dispatcher.DispatchTransition(new BoardBindingTransition(moved.Id, moved.Version, BoardBindingRules.EventExit, priorColumn, moved.Column), cancellationToken).ConfigureAwait(false);
        if (exit.IsError)
        {
            return exit.Error;
        }

        var enter = await dispatcher.DispatchTransition(new BoardBindingTransition(moved.Id, moved.Version, BoardBindingRules.EventEnter, priorColumn, moved.Column), cancellationToken).ConfigureAwait(false);
        return enter.IsError ? enter.Error : Unit.Value;
    }

    // why: a run that still waits was for a column the card has left; dropped before the new column's run is asked for, so a card moved out and back waits once.
    // A failure here never stops that start: a stale run is ended when its turn comes (GraphRunStarter).
    private static async ValueTask DropWaiting(ICardRuns? runs, BoardCardId card, string by, CancellationToken cancellationToken)
    {
        if (runs is null)
        {
            return;
        }

        var active = await runs.Active(card, cancellationToken).ConfigureAwait(false);
        if (active.IsError)
        {
            return;
        }

        foreach (var run in active.Value.Where(static r => r.Status == WorkflowRunStatus.Queued && BoardRunOrigin.EnteredColumn(r.Trigger) is not null))
        {
            _ = await runs.CancelQueued(run.Id, by, cancellationToken).ConfigureAwait(false);
        }
    }
}
