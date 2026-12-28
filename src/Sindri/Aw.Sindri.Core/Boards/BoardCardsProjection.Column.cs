using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Core.Boards;

// where a card stands in its column's skills (issue 6774)
internal sealed partial class BoardCardsProjection
{
    // why: no history line, so the card's stay in its column is the same one and no skill starts again
    private async ValueTask<Result<Unit>> ColumnRenamed(Fold fold)
    {
        var payload = events.Payload<BoardLayoutUpdated>(fold.Recorded);
        if (payload.IsError || payload.Value.Column is not { } rename)
        {
            return payload.IsError ? payload.Error : Unit.Value;
        }

        var held = await fold.Rows.Where<BoardCardRow>(ViewNames.BoardCards, ViewColumn.Board, payload.Value.Board.Value, fold.Cancellation).ConfigureAwait(false);
        if (held.IsError)
        {
            return held.Error;
        }

        foreach (var card in held.Value.Where(c => string.Equals(c.Column, rename.From, StringComparison.OrdinalIgnoreCase)))
        {
            var put = await fold.Rows.Put(ViewNames.BoardCards, card.Id.Value, card with { Column = rename.To }, fold.Cancellation).ConfigureAwait(false);
            if (put.IsError)
            {
                return put.Error;
            }
        }

        return Unit.Value;
    }

    private async ValueTask<Result<Unit>> ColumnStarted(Fold fold)
    {
        var payload = events.Payload<BoardColumnStarted>(fold.Recorded);
        if (payload.IsError)
        {
            return payload.Error;
        }

        var held = await fold.Card(payload.Value.Card).ConfigureAwait(false);
        return held.IsError || held.Value is not { } card
            ? held.IsError ? held.Error : Unit.Value
            : await ColumnLine(fold, card, new ColumnSequence(payload.Value.Entry, payload.Value.Skills) { Request = payload.Value.Request }).ConfigureAwait(false);
    }

    private async ValueTask<Result<Unit>> ColumnReported(Fold fold)
    {
        var payload = events.Payload<BoardColumnReported>(fold.Recorded);
        if (payload.IsError)
        {
            return payload.Error;
        }

        var held = await fold.Card(payload.Value.Card).ConfigureAwait(false);
        return held.IsError || held.Value is not { ColumnRun: { } run } card || run.Entry != payload.Value.Entry
            ? held.IsError ? held.Error : Unit.Value
            : await ColumnLine(fold, card, run with { Reported = payload.Value.Report }).ConfigureAwait(false);
    }

    // why: the card already shows its auto-move line, so the column's line needs no view or app of its own
    private static ValueTask<Result<Unit>> ColumnLine(Fold fold, BoardCardRow card, ColumnSequence run)
    {
        var text = run.Line();
        return fold.Put(card with { ColumnRun = run, AutoMove = new BoardCardAutoMove("column-skill", text, fold.At, Run: null) }, fold.Line(card, BoardCardChange.AutoMove) with { Reason = text });
    }
}
