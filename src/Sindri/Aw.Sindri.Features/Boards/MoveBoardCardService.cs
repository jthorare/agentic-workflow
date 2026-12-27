using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Moves a card by hand (boards spec REQ-9; desk, the owner's) through <see cref="IBoardCards.Move"/>, with the card's lock held (<see cref="ICardAutomationGate.Owner"/>): it
/// waits for an automated move or start in flight on that card, so the owner's move lands after it and is the one that stays.
/// Captures the pre-move column inside the card lock and, after the lock is released, dispatches matching 'exit' and 'enter' column-to-workflow bindings (issue 5248).
/// </summary>
/// <param name="gate">The card's lock.</param>
/// <param name="cards">The card writer.</param>
/// <param name="callers">The caller.</param>
/// <param name="dispatcher">Optional column-to-workflow binding dispatcher (issue 5248).</param>
/// <param name="runs">Optional runs of a card: a move drops the ones that still wait for their turn (issue 6927).</param>
internal sealed class MoveBoardCardService(ICardAutomationGate gate, IBoardCards cards, ICallerContextAccessor callers, IBoardBindingDispatcher? dispatcher = null, ICardRuns? runs = null) : IService<MoveBoardCardRequest, BoardCardResponse>
{
    public async ValueTask<Result<BoardCardResponse>> Handle(MoveBoardCardRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var caller = BoardCardCalls.Caller(callers, "MoveBoardCard");
        if (caller.IsError)
        {
            return caller.Error;
        }

        var card = BoardCardCalls.Card(request.Card);
        if (card.IsError)
        {
            return card.Error;
        }

        var move = new BoardCardMoving(card.Value, request.Column ?? string.Empty, request.Version);
        var moved = await gate.Owner(card.Value, ct => MoveCapturingPrior(card.Value, move, ct), cancellationToken).ConfigureAwait(false);
        if (moved.IsError)
        {
            return moved.Error;
        }

        if (moved.Value.Written.Changed)
        {
            var dispatched = await DispatchMove(moved.Value.PriorColumn, moved.Value.Written.Card, caller.Value.Actor, cancellationToken).ConfigureAwait(false);
            if (dispatched.IsError)
            {
                return dispatched.Error;
            }
        }

        return BoardCardCalls.Answer(caller.Value, Results.Success(moved.Value.Written));
    }

    private async ValueTask<Result<(string? PriorColumn, BoardCardWritten Written)>> MoveCapturingPrior(BoardCardId card, BoardCardMoving move, CancellationToken ct)
    {
        string? priorColumn = null;
        if (dispatcher is not null)
        {
            var before = await cards.Get(card, ct).ConfigureAwait(false);
            if (before.IsError)
            {
                return before.Error;
            }

            priorColumn = before.Value?.Card.Column;
        }

        var written = await cards.Move(move, ct).ConfigureAwait(false);
        return written.IsError ? written.Error : (priorColumn, written.Value);
    }

    private async ValueTask<Result<Unit>> DispatchMove(string? priorColumn, BoardCardRow moved, string by, CancellationToken cancellationToken)
    {
        if (string.Equals(priorColumn, moved.Column, StringComparison.OrdinalIgnoreCase))
        {
            return Unit.Value;
        }

        var dropped = await DropWaiting(moved.Id, by, cancellationToken).ConfigureAwait(false);
        if (dropped.IsError || dispatcher is null)
        {
            return dropped;
        }

        var exit = await dispatcher.DispatchTransition(new BoardBindingTransition(moved.Id, moved.Version, BoardBindingRules.EventExit, priorColumn, moved.Column), cancellationToken).ConfigureAwait(false);
        if (exit.IsError)
        {
            return exit.Error;
        }

        var enter = await dispatcher.DispatchTransition(new BoardBindingTransition(moved.Id, moved.Version, BoardBindingRules.EventEnter, priorColumn, moved.Column), cancellationToken).ConfigureAwait(false);
        return enter.IsError ? enter.Error : Unit.Value;
    }

    // why: a run that still waits was for a column the card has left; dropped before the new column's run is asked for, so a card moved out and back waits once
    private async ValueTask<Result<Unit>> DropWaiting(BoardCardId card, string by, CancellationToken cancellationToken)
    {
        if (runs is null)
        {
            return Unit.Value;
        }

        var active = await runs.Active(card, cancellationToken).ConfigureAwait(false);
        if (active.IsError)
        {
            return active.Error;
        }

        foreach (var run in active.Value.Where(static r => r.Status == WorkflowRunStatus.Queued && BoardRunOrigin.EnteredColumn(r.Trigger) is not null))
        {
            var cancelled = await runs.CancelQueued(run.Id, by, cancellationToken).ConfigureAwait(false);
            if (cancelled.IsError)
            {
                return cancelled.Error;
            }
        }

        return Unit.Value;
    }
}
