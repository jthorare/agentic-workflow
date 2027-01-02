using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Shows a pull request on its card (issue 6750): it becomes the card's main link. A card left of the pull request's column ('Drafts' for a draft, else 'In Review') moves there when Auto-move
/// is on, and says why it stays when it is off. A card stays for a pull request that was already old when found, and says so. A pull request the card held before is left as it is, so a repeat changes nothing and a replaced link doesn't come back; only a move that a restart cut off is made up. The caller holds the
/// card's lock.
/// </summary>
/// <param name="store">The board views and the ledger.</param>
/// <param name="cards">The card writer, which refuses a pull request that another card holds.</param>
/// <param name="time">Paces the retry of a write the views were not ready for.</param>
[AwService(AwServiceLifetime.Scoped)]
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

        // why: a process that ends between the link and the move leaves the move owed, and the same finder pays it
        if (string.Equals(card.PrimaryPr, pull.Pr, StringComparison.OrdinalIgnoreCase))
        {
            return pull.Moves && string.Equals(Owed(history.Value, pull.Pr), pull.From, StringComparison.Ordinal)
                ? await Resume(card, pull, cancellationToken).ConfigureAwait(false)
                : false;
        }

        return Held(history.Value, pull.Pr) ? false : await LinkAndArrive(card, pull, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<bool>> LinkAndArrive(BoardCardRow card, CardPull pull, CancellationToken cancellationToken)
    {
        var ahead = await Ahead(card, pull, cancellationToken).ConfigureAwait(false);
        if (ahead.IsError)
        {
            return ahead.Error;
        }

        var link = new BoardCardLinking(card.Id, BoardCardLinkKind.Pr, pull.Pr, Primary: true, pull.From);
        var linked = await CardWrites.WhenViewsAreReady(ct => cards.Link(link, ct), time, cancellationToken).ConfigureAwait(false);
        if (linked.IsError)
        {
            return linked.Error;
        }

        var arrived = pull.Moves && ahead.Value is { } to ? await Arrive(card, pull, to, linked.Value.Card.Version, cancellationToken).ConfigureAwait(false) : Results.Success(value: false);
        return arrived.IsError ? arrived.Error : true;
    }

    /// <summary>
    /// Who linked the card's pull request and has not yet moved the card to 'In Review' or said why not. The sweep's own move to 'Drafts' leaves it owed, so a draft that is marked ready moves on;
    /// a move by a person, or to another column, ends it.
    /// </summary>
    /// <param name="history">The card's history.</param>
    /// <param name="pr">The pull request the card shows.</param>
    /// <returns>The 'From' of the link; null when nothing is owed.</returns>
    internal static string? Owed(IReadOnlyList<BoardCardHistoryRow> history, string pr)
    {
        var target = BoardCardTarget.OfPr(pr);
        var linked = history.Where(l => l.Change == BoardCardChange.Linked && string.Equals(l.Target, target, StringComparison.OrdinalIgnoreCase)).MaxBy(static l => l.Sequence);
        return linked is null || history.Any(l => l.Sequence > linked.Sequence && Ends(l))
            ? null
            : linked.From;
    }

    private static bool Ends(BoardCardHistoryRow line) =>
        line.Change is BoardCardChange.AutoMove or BoardCardChange.Reopened
        || (line.Change == BoardCardChange.Moved && (BoardAutoChain.IsPerson(line.Actor) || !InDrafts(line.Column)));

    private static bool InDrafts(string? column) => string.Equals(column, DefaultBoard.Drafts, StringComparison.OrdinalIgnoreCase);

    // a conflict is not a hold: once the other card lets the pull request go, this one gets it
    private static bool Held(IReadOnlyList<BoardCardHistoryRow> history, string pr)
    {
        var target = BoardCardTarget.OfPr(pr);
        return history.Any(l => (l.IsHold() && string.Equals(l.Target, target, StringComparison.OrdinalIgnoreCase)) || string.Equals(l.Replaced, pr, StringComparison.OrdinalIgnoreCase));
    }

    private async ValueTask<Result<bool>> Resume(BoardCardRow card, CardPull pull, CancellationToken cancellationToken)
    {
        // why: the 24 hours are for finding a pull request; one that was marked ready while its card waits in 'Drafts' is news
        var now = InDrafts(card.Column) ? pull with { Old = false } : pull;
        var ahead = await Ahead(card, now, cancellationToken).ConfigureAwait(false);
        return ahead is { IsSuccess: true, Value: { } to }
            ? await Arrive(card, now, to, card.Version, cancellationToken).ConfigureAwait(false)
            : ahead.IsError ? ahead.Error : false;
    }

    // the pull request's column when the card is left of it, with whether the board moves cards
    private async ValueTask<Result<(string Column, bool AutoMove)?>> Ahead(BoardCardRow card, CardPull pull, CancellationToken cancellationToken)
    {
        var board = await store.Views.Get<BoardRow>(ViewNames.Boards, card.Board.Value, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return board.Error;
        }

        var wanted = pull.Draft ? DefaultBoard.Drafts : DefaultBoard.InReview;
        return board.Value is { } found && BoardCardRules.Column(found.Columns, wanted) is { } column && LeftOf(found.Columns, card.Column, column)
            ? (column, found.AutoMove)
            : Results.Success<(string Column, bool AutoMove)?>(value: null);
    }

    // the card goes to the column, or says why it doesn't. True when something was written
    private async ValueTask<Result<bool>> Arrive(BoardCardRow card, CardPull pull, (string Column, bool AutoMove) to, long version, CancellationToken cancellationToken)
    {
        var (column, autoMove) = to;
        if (!autoMove || pull.Old)
        {
            var why = autoMove ? BoardAutoMoveReasons.PullRequestOld : BoardAutoMoveReasons.PullRequestOpen;
            return await Say(card, pull, column, why, cancellationToken).ConfigureAwait(false);
        }

        var move = new BoardCardMoving(card.Id, column, version, Automated: true) { Run = pull.Run };
        var moved = await CardWrites.WhenViewsAreReady(ct => cards.Move(move, ct), time, cancellationToken).ConfigureAwait(false);
        return moved.IsError ? moved.Error : true;
    }

    private static bool LeftOf(IReadOnlyList<string> columns, string column, string other) =>
        columns.TakeWhile(c => !string.Equals(c, other, StringComparison.Ordinal)).Contains(column, StringComparer.OrdinalIgnoreCase);

    private async ValueTask<Result<bool>> Say(BoardCardRow card, CardPull pull, string column, string why, CancellationToken cancellationToken)
    {
        if (store.Held.Current is not { } grant)
        {
            return BoardBindings.NotRunning();
        }

        var said = new BoardBindingSettled(card.Id, Moved: false, why, column, pull.Run);
        var entry = store.Events.Entry(EventTypes.BoardBindingSettled, said, $"board.pull.shown:{pull.Pr}:{card.Id.Value}");
        var appended = await store.Ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : true;
    }
}
