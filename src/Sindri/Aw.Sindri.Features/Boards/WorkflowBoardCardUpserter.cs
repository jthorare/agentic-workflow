using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Upserts a board card for a workflow under <see cref="ICardAutomationGate"/> so hands-off cards refuse automated updates with SND-BOARD-003.</summary>
/// <param name="upsertCard">Upserts the card.</param>
/// <param name="details">Replaces the card's notes.</param>
/// <param name="callers">Enters 'service:workflow'.</param>
/// <param name="cardGate">Per-card automation lock guarding hands-off cards.</param>
/// <param name="views">Reads card hands-off state under the card lock.</param>
/// <param name="ledger">Reads ledger head for view catch-up.</param>
/// <param name="progress">Waits for views to reach ledger head.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class WorkflowBoardCardUpserter(
    UpsertBoardCardService upsertCard,
    IBoardCardDetails details,
    ICallerContextAccessor callers,
    ICardAutomationGate cardGate,
    IBoardViewReader views,
    IBoardLedger ledger,
    IProjectorStatus progress)
{
    public async ValueTask<Result<BoardCardMade>> Upsert(BoardCardToUpsert card, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);
        if (BoardCardIds.TryDeterministic(card.Board, card.LinearIssue, card.Workspace, card.LocalKey) is not null)
        {
            // why: the lock and the hands-off check are those of the card the write lands on, which another source may have made
            var source = card.LinearIssue is null ? BoardCardIds.Local(card.LocalKey!.Trim()) : BoardCardIds.Linear(card.LinearIssue, card.Workspace)!;
            var standing = await BoardCardStanding.Of(views, card.Board, source, card.IssueKey, cancellationToken).ConfigureAwait(false);
            if (standing.IsError)
            {
                return standing.Error;
            }

            var held = await HeldElsewhere(card, standing.Value, source, cancellationToken).ConfigureAwait(false);
            return held.IsError ? held.Error
                : held.Value is { } other ? other
                : await cardGate.Owner(standing.Value, ct => GuardedUpsert(standing.Value, card, ct), cancellationToken).ConfigureAwait(false);
        }

        return card.Evidence is null
            ? await RunUpsert(card, cancellationToken).ConfigureAwait(false)
            : SindriErrors.InvalidInput.With("a card with evidence needs a Linear issue or a local key");
    }

    // the card of other work that holds the evidence, or null; asked before the upsert, so a refused link leaves no card behind
    private async ValueTask<Result<BoardCardMade?>> HeldElsewhere(
        BoardCardToUpsert card, BoardCardId id, BoardCardSource source, CancellationToken cancellationToken)
    {
        if (card.Evidence is not { } evidence)
        {
            return Results.Success<BoardCardMade?>(value: null);
        }

        if (BoardCardTarget.Of(BoardCardLinkKind.Evidence, evidence) is not { } target)
        {
            return SindriErrors.InvalidInput.With($"evidence is 1 to {BoardCardTarget.MaxRef} characters on one line");
        }

        var ready = await ViewsReady.Wait(progress, ledger, "the card wasn't changed", cancellationToken).ConfigureAwait(false);
        if (ready.IsError)
        {
            return ready.Error;
        }

        var lines = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Target, target, cancellationToken).ConfigureAwait(false);
        if (lines.IsError)
        {
            return lines.Error;
        }

        var asking = new BoardCardRow(id, card.Board, string.Empty, card.Title, card.IssueKey, PrimaryPr: null, HandsOff: false, Version: 1, default, source);
        var holder = await BoardCards.Holder(views, asking, lines.Value, cancellationToken).ConfigureAwait(false);
        return holder.IsError ? holder.Error
            : holder.Value is { } other ? await Held(other, cancellationToken).ConfigureAwait(false)
            : Results.Success<BoardCardMade?>(value: null);
    }

    private async ValueTask<Result<BoardCardMade?>> Held(BoardCardId id, CancellationToken cancellationToken)
    {
        var row = await views.Get<BoardCardRow>(ViewNames.BoardCards, id.Value, cancellationToken).ConfigureAwait(false);
        return row.IsError ? row.Error
            : row.Value is { } card ? new BoardCardMade(card.Id, card.Board, card.Column, card.Version, Changed: false) { HeldElsewhere = true }
            : Results.Success<BoardCardMade?>(value: null);
    }

    private async ValueTask<Result<BoardCardMade>> GuardedUpsert(BoardCardId cardId, BoardCardToUpsert card, CancellationToken cancellationToken)
    {
        var current = await CardAutomationGate.Fresh(views, ledger, progress, cardId, cancellationToken).ConfigureAwait(false);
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
        if (upserted.IsError)
        {
            return upserted.Error;
        }

        var row = upserted.Value.Card;
        var made = new BoardCardMade(row.Id, row.Board, row.Column, row.Version, upserted.Value.Changed);
        if (card.Notes is null)
        {
            return made;
        }

        var noted = await details.SetDetails(new BoardCardDetailing(made.CardId, card.Notes), cancellationToken).ConfigureAwait(false);
        return noted.IsError ? noted.Error : made with { Changed = made.Changed || noted.Value.Changed };
    }
}
