using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Upserts a board card for a workflow under <see cref="ICardAutomationGate"/> so hands-off cards refuse automated updates with SND-BOARD-003.</summary>
/// <param name="upsertCard">Upserts the card.</param>
/// <param name="callers">Enters 'service:workflow'.</param>
/// <param name="cardGate">Per-card automation lock guarding hands-off cards.</param>
/// <param name="views">Reads card hands-off state under the card lock.</param>
/// <param name="ledger">Reads ledger head for view catch-up.</param>
/// <param name="progress">Waits for views to reach ledger head.</param>
internal sealed class WorkflowBoardCardUpserter(UpsertBoardCardService upsertCard, ICallerContextAccessor callers, ICardAutomationGate cardGate, IViewReader views, ILedgerStore ledger, IProjectorStatus progress)
{
    public async ValueTask<Result<BoardCardMade>> Upsert(BoardCardToUpsert card, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);
        if (BoardCardIds.TryDeterministic(card.Board, card.LinearIssue, card.Workspace, card.LocalKey) is { } existingId)
        {
            return await cardGate.Owner(existingId, ct => GuardedUpsert(existingId, card, ct), cancellationToken).ConfigureAwait(false);
        }

        return await RunUpsert(card, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<BoardCardMade>> GuardedUpsert(BoardCardId cardId, BoardCardToUpsert card, CancellationToken cancellationToken)
    {
        var ready = await ViewsReady.Wait(progress, ledger, "the board card wasn't written", cancellationToken).ConfigureAwait(false);
        if (ready.IsError)
        {
            return ready.Error;
        }

        var current = await views.Get<BoardCardRow>(ViewNames.BoardCards, cardId.Value, cancellationToken).ConfigureAwait(false);
        if (current.IsError)
        {
            return current.Error;
        }

        if (current.Value is { HandsOff: true })
        {
            return CardAutomationGate.HandsOff(cardId);
        }

        return await RunUpsert(card, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<BoardCardMade>> RunUpsert(BoardCardToUpsert card, CancellationToken cancellationToken)
    {
        using var entered = callers.EnterService("workflow");
        var upserted = await upsertCard.Handle(
            new UpsertBoardCardRequest(card.Board.Value, card.Title, card.LinearIssue, card.IssueKey, card.Workspace, card.LocalKey, card.Column),
            cancellationToken).ConfigureAwait(false);
        return upserted.IsError ? upserted.Error : new BoardCardMade(upserted.Value.Card.Id, upserted.Value.Card.Board, upserted.Value.Card.Column, upserted.Value.Card.Version, upserted.Value.Changed);
    }
}
