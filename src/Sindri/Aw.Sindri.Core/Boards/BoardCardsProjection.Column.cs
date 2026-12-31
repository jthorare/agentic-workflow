using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Core.Boards;

// where a card stands in its column's skills (issue 6774)
internal sealed partial class BoardCardsProjection
{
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
            : await ColumnLine(fold, card, new ColumnSequence(payload.Value.Entry, payload.Value.Skills, payload.Value.Position ?? 1) { Request = payload.Value.Request }).ConfigureAwait(false);
    }

    private async ValueTask<Result<Unit>> ColumnReported(Fold fold)
    {
        var payload = events.Payload<BoardColumnReported>(fold.Recorded);
        if (payload.IsError)
        {
            return payload.Error;
        }

        var held = await fold.Card(payload.Value.Card).ConfigureAwait(false);
        return held.IsError || held.Value is not { ColumnRun: { } run } card || run.Entry != payload.Value.Entry || run.Position != payload.Value.Position
            ? held.IsError ? held.Error : Unit.Value
            : await ColumnLine(fold, card, run with { Reported = payload.Value.Report }).ConfigureAwait(false);
    }

    // why: the card already shows its auto-move line, so the column's line needs no view or app of its own
    private static ValueTask<Result<Unit>> ColumnLine(Fold fold, BoardCardRow card, ColumnSequence run)
    {
        var text = run.Line();
        return fold.Put(card with { ColumnRun = run, AutoMove = new BoardCardAutoMove(BoardAutoMoveReasons.ColumnSkill, text, fold.At, Run: null) }, fold.Line(card, BoardCardChange.AutoMove) with { Reason = text });
    }
}
