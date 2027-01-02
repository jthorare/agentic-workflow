using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Core.NeedsYou;

internal sealed partial class NeedsYouProjection
{
    // a card that Auto-move stopped has a row for as long as the card shows that sentence (BoardCardsProjection.Settled)
    private ValueTask<Result<Unit>> OfCard(LedgerEvent recorded, IViewRows rows, CancellationToken cancellationToken) => recorded.Envelope.Type switch
    {
        EventTypes.BoardBindingSettled => Settled(recorded, rows, cancellationToken),
        EventTypes.BoardColumnReported => Reported(recorded, rows, cancellationToken),
        EventTypes.BoardArchived => BoardArchive(recorded, rows, cancellationToken),
        EventTypes.BoardColumnStarted => Unstop<BoardColumnStarted>(recorded, rows, static p => p.Card, cancellationToken),
        EventTypes.BoardCardMoved => Unstop<BoardCardMoved>(recorded, rows, static p => p.Card, cancellationToken),
        EventTypes.BoardCardFlagsSet => Unstop<BoardCardFlagsSet>(recorded, rows, static p => p.Card, cancellationToken),
        EventTypes.BoardCardReopened => Unstop<BoardCardReopened>(recorded, rows, static p => p.Card, cancellationToken),
        EventTypes.BoardCardArchiveSet => Unstop<BoardCardArchiveSet>(recorded, rows, static p => p.Card, cancellationToken),
        EventTypes.BoardCardRemoved => Unstop<BoardCardRemoved>(recorded, rows, static p => p.Card, cancellationToken),
        _ => ValueTask.FromResult(Results.Success(Unit.Value)),
    };

    private async ValueTask<Result<Unit>> Settled(LedgerEvent recorded, IViewRows rows, CancellationToken cancellationToken)
    {
        var settled = events.Payload<BoardBindingSettled>(recorded);
        if (settled.IsError)
        {
            return settled.Error;
        }

        var p = settled.Value;
        if (p.Moved || BoardAutoMoveReasons.Text(p.Reason, p.Column, p.Detail) is not { } why)
        {
            return Unit.Value;
        }

        if (!string.Equals(p.Reason, BoardAutoMoveReasons.ChainStopped, StringComparison.Ordinal))
        {
            return await Unstop(rows, p.Card, cancellationToken).ConfigureAwait(false);   // the card shows another sentence now
        }

        var card = await rows.Get<BoardCardRow>(ViewNames.BoardCards, p.Card.Value, cancellationToken).ConfigureAwait(false);
        if (card.IsError || card.Value is not { Archived: false } row)
        {
            return card.IsError ? card.Error : Unit.Value;
        }

        return await Put(rows, NeedsYouRows.ForCardStopped(row, why, recorded.Envelope.OccurredAt, scrubber), recorded, cancellationToken).ConfigureAwait(false);
    }

    // a report about the column the card stands in puts the column's line in the sentence's place; a late one changes nothing (BoardCardsProjection.ColumnReported)
    private async ValueTask<Result<Unit>> Reported(LedgerEvent recorded, IViewRows rows, CancellationToken cancellationToken)
    {
        var reported = events.Payload<BoardColumnReported>(recorded);
        if (reported.IsError)
        {
            return reported.Error;
        }

        var card = await rows.Get<BoardCardRow>(ViewNames.BoardCards, reported.Value.Card.Value, cancellationToken).ConfigureAwait(false);
        return card.IsError || card.Value?.ColumnRun is not { } run || run.Entry != reported.Value.Entry || run.Position != reported.Value.Position
            ? card.IsError ? card.Error : Unit.Value
            : await Unstop(rows, reported.Value.Card, cancellationToken).ConfigureAwait(false);
    }

    // an archived board asks for nothing; a restored one asks again about the cards that still say they stopped
    private async ValueTask<Result<Unit>> BoardArchive(LedgerEvent recorded, IViewRows rows, CancellationToken cancellationToken)
    {
        var archive = events.Payload<BoardArchived>(recorded);
        if (archive.IsError)
        {
            return archive.Error;
        }

        var cards = await rows.Where<BoardCardRow>(ViewNames.BoardCards, ViewColumn.Board, archive.Value.Board.Value, cancellationToken).ConfigureAwait(false);
        if (cards.IsError)
        {
            return cards.Error;
        }

        foreach (var card in cards.Value.Where(static c => !c.Archived && string.Equals(c.AutoMove?.Reason, BoardAutoMoveReasons.ChainStopped, StringComparison.Ordinal)))
        {
            var written = archive.Value.Archived || card.AutoMove is not { } stop
                ? await Unstop(rows, card.Id, cancellationToken).ConfigureAwait(false)
                : await Put(rows, NeedsYouRows.ForCardStopped(card, stop.Text, stop.At, scrubber), recorded, cancellationToken).ConfigureAwait(false);
            if (written.IsError)
            {
                return written.Error;
            }
        }

        return Unit.Value;
    }

    private async ValueTask<Result<Unit>> Unstop<T>(LedgerEvent recorded, IViewRows rows, Func<T, BoardCardId> card, CancellationToken cancellationToken)
        where T : class
    {
        var payload = events.Payload<T>(recorded);
        return payload.IsError ? payload.Error : await Unstop(rows, card(payload.Value), cancellationToken).ConfigureAwait(false);
    }

    private static ValueTask<Result<Unit>> Unstop(IViewRows rows, BoardCardId card, CancellationToken cancellationToken) =>
        rows.Delete(ViewNames.NeedsYou, NeedsYouRowIds.CardStopped(card).Value, cancellationToken);
}
