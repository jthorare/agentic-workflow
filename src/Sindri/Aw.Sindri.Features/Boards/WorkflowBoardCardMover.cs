using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Features.Boards;

/// <summary>Moves a card for a workflow under <see cref="ICardAutomationGate"/>, so a hands-off card refuses it with SND-BOARD-003, and then starts what the columns start.</summary>
/// <param name="cards">The card writer.</param>
/// <param name="callers">Enters 'service:workflow'.</param>
/// <param name="cardGate">Per-card automation lock guarding hands-off cards.</param>
/// <param name="time">Paces the wait for the views after the move.</param>
/// <param name="dispatcher">Optional column-to-workflow binding dispatcher.</param>
/// <param name="runs">Optional runs of a card: a move drops the ones that still wait for their turn.</param>
internal sealed class WorkflowBoardCardMover(
    IBoardCards cards, ICallerContextAccessor callers, ICardAutomationGate cardGate, TimeProvider time, IBoardBindingDispatcher? dispatcher = null, ICardRuns? runs = null)
{
    private static readonly JsonElement _applied = JsonElement.Parse("\"applied\"");

    public async ValueTask<Result<BoardCardMovedResult>> Move(BoardCardToMove move, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(move);
        using var entered = callers.EnterService("workflow");
        var moved = await cardGate.Automated(move.Card, (card, ct) => Write(card, move.Column, ct), cancellationToken).ConfigureAwait(false);
        if (moved.IsError)
        {
            return moved.Error;
        }

        var (from, written) = moved.Value;
        if (written.Changed)
        {
            var started = await CardMoveTransitions.Dispatch(dispatcher, runs, new CardMoveMade(from, written.Card, "service:workflow"), time, cancellationToken).ConfigureAwait(false);
            if (started.IsError)
            {
                // why: the engine runs a step again when the views lag, and that run would find the card moved, start nothing and succeed; 'outcome' says the write is made
                return started.Error.WithExtension("outcome", _applied);
            }
        }

        return new BoardCardMovedResult(written.Card.Id, written.Card.Column, written.Card.Version, written.Changed);
    }

    private async ValueTask<Result<(string From, BoardCardWritten Written)>> Write(BoardCardRow card, string column, CancellationToken cancellationToken)
    {
        var written = await cards.Move(new BoardCardMoving(card.Id, column, card.Version, Automated: true), cancellationToken).ConfigureAwait(false);
        return written.IsError ? written.Error : (card.Column, written.Value);
    }
}
