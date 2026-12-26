using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Shows a pull request on its card (issue 6750): it becomes the card's main link. A card left of the pull request's column ('Drafts' for a draft, else 'In Review') moves there when Auto-move
/// is on, and says why it stays when it is off. A pull request the card held before is left as it is, so a repeat changes nothing and a replaced link doesn't come back. The caller holds the
/// card's lock.
/// </summary>
/// <param name="store">The board views and the ledger.</param>
/// <param name="cards">The card writer, which refuses a pull request that another card holds.</param>
/// <param name="time">Paces the retry of a write the views were not ready for.</param>
internal sealed class CardPullShown(BoardBindings store, IBoardCards cards, TimeProvider time)
{
    /// <summary>Shows the pull request on the card.</summary>
    /// <param name="card">The card as it is now.</param>
    /// <param name="pull">The pull request.</param>
    /// <param name="cancellationToken">Cancels the reads and the writes.</param>
    /// <returns>True when the card got it, false when it had it before; or why the card refused it.</returns>
    internal async ValueTask<Result<bool>> Show(BoardCardRow card, CardPull pull, CancellationToken cancellationToken)
    {
        var history = await store.Views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, card.Id.Value, cancellationToken).ConfigureAwait(false);
        if (history.IsError)
        {
            return history.Error;
        }

        if (Held(card, history.Value, pull.Pr))
        {
            return false;
        }

        var link = new BoardCardLinking(card.Id, BoardCardLinkKind.Pr, pull.Pr, Primary: true, pull.From);
        var linked = await CardWrites.WhenViewsAreReady(ct => cards.Link(link, ct), time, cancellationToken).ConfigureAwait(false);
        if (linked.IsError)
        {
            return linked.Error;
        }

        var arrived = pull.Moves ? await Arrive(card, pull, linked.Value.Card.Version, cancellationToken).ConfigureAwait(false) : Results.Ok();
        return arrived.IsError ? arrived.Error : true;
    }

    // a conflict is not a hold: once the other card lets the pull request go, this one gets it
    private static bool Held(BoardCardRow card, IReadOnlyList<BoardCardHistoryRow> history, string pr)
    {
        var target = BoardCardTarget.OfPr(pr);
        return string.Equals(card.PrimaryPr, pr, StringComparison.OrdinalIgnoreCase)
            || history.Any(l => (l.IsHold() && string.Equals(l.Target, target, StringComparison.OrdinalIgnoreCase)) || string.Equals(l.Replaced, pr, StringComparison.OrdinalIgnoreCase));
    }

    // the card goes to the pull request's column, or says why it doesn't; one that is there or further right stays
    private async ValueTask<Result<Unit>> Arrive(BoardCardRow card, CardPull pull, long version, CancellationToken cancellationToken)
    {
        var board = await store.Views.Get<BoardRow>(ViewNames.Boards, card.Board.Value, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return board.Error;
        }

        var wanted = pull.Draft ? BoardPrOnlyCard.Drafts : BoardPrOnlyCard.InReview;
        if (board.Value is not { } found || BoardCardRules.Column(found.Columns, wanted) is not { } column || !LeftOf(found.Columns, card.Column, column))
        {
            return Results.Ok();
        }

        if (!found.AutoMove)
        {
            return await Say(card, pull, column, cancellationToken).ConfigureAwait(false);
        }

        var move = new BoardCardMoving(card.Id, column, version, Automated: true) { Run = pull.Run };
        var moved = await CardWrites.WhenViewsAreReady(ct => cards.Move(move, ct), time, cancellationToken).ConfigureAwait(false);
        return moved.IsError ? moved.Error : Results.Ok();
    }

    private static bool LeftOf(IReadOnlyList<string> columns, string column, string other) =>
        columns.TakeWhile(c => !string.Equals(c, other, StringComparison.Ordinal)).Contains(column, StringComparer.OrdinalIgnoreCase);

    private async ValueTask<Result<Unit>> Say(BoardCardRow card, CardPull pull, string column, CancellationToken cancellationToken)
    {
        if (store.Held.Current is not { } grant)
        {
            return BoardBindings.NotRunning();
        }

        var said = new BoardBindingSettled(card.Id, Moved: false, BoardAutoMoveReasons.PullRequestOpen, column, pull.Run);
        var entry = store.Events.Entry(EventTypes.BoardBindingSettled, said, $"board.pull.shown:{pull.Pr}:{card.Id.Value}");
        var appended = await store.Ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Results.Ok();
    }
}
