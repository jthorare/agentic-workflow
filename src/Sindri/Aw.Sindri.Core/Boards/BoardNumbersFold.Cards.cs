using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Core.Boards;

/// <summary>The card and pull request events.</summary>
public sealed partial class BoardNumbersFold
{
    private static void CardFolds(Dictionary<string, Func<BoardNumbersFold, LedgerEvent, Error?>> folds)
    {
        folds[EventTypes.BoardLayoutUpdated] = static (f, e) => f.Read<BoardLayoutUpdated>(e, f.Renamed);
        folds[EventTypes.BoardCardAdded] = static (f, e) => f.Read<BoardCardAdded>(e, p => f.Added(p, e));
        folds[EventTypes.BoardCardUpdated] = static (f, e) => f.Read<BoardCardUpdated>(e, p => f.On(p.Card, c => c.Title = p.Title));
        folds[EventTypes.BoardCardMoved] = static (f, e) => f.Read<BoardCardMoved>(e, p => f.On(p.Card, c => f.Moved(c, p.Column, e)));
        folds[EventTypes.BoardCardReopened] = static (f, e) => f.Read<BoardCardReopened>(e, p => f.On(p.Card, c => f.Reopened(c, p.Column, e)));
        folds[EventTypes.BoardCardPrBound] = static (f, e) => f.Read<BoardCardPrBound>(e, p => f.On(p.Card, c => Bound(c, p.PrimaryPr)));
        folds[EventTypes.BoardCardFlagsSet] = static (f, e) => f.Read<BoardCardFlagsSet>(e, p => f.On(p.Card, c => f.Flagged(c, p.HandsOff, e)));
        folds[EventTypes.BoardCardLinked] = static (f, e) => f.Read<BoardCardLinked>(e, p => f.On(p.Card, c => f.Linked(c, p)));
        folds[EventTypes.BoardPrClosed] = static (f, e) => f.Read<BoardPrClosed>(e, p =>
        {
            if (p.Merged == true)
            {
                _ = f._merged.Add(p.Pr);
            }
        });
        folds[EventTypes.BoardPrObserved] = static (f, e) => f.Read<BoardPrObserved>(e, p =>
        {
            if (string.Equals(p.Kind, "merged", StringComparison.Ordinal))
            {
                _ = f._merged.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{p.Repo}#{p.Number}"));
            }
        });
    }

    private static void Bound(BoardNumbersCard card, string? pr)
    {
        if (pr is not null)
        {
            _ = card.Prs.Add(pr);
        }
    }

    private void On(BoardCardId id, Action<BoardNumbersCard> change)
    {
        if (_cards.TryGetValue(id, out var card))
        {
            change(card);
        }
    }

    private void Added(BoardCardAdded added, LedgerEvent recorded)
    {
        if (added.Board != _board)
        {
            return;
        }

        var card = new BoardNumbersCard { Title = added.Title };
        _cards[added.Card] = card;
        Bound(card, added.PrimaryPr);
        Touch(card, recorded.Envelope.OccurredAt);
        Entered(card, added.Column, recorded);
    }

    private void Entered(BoardNumbersCard card, string column, LedgerEvent recorded)
    {
        var at = recorded.Envelope.OccurredAt;
        if (Inside(at))
        {
            card.Moves.Add(new BoardNumbersMove(card.Column, column, recorded.Envelope.Actor, at));
        }

        card.Column = column;
    }

    // why: the ledger's older events hold the old names, and the board's columns are compared by the ones it has now
    private void Renamed(BoardLayoutUpdated written)
    {
        if (written.Board != _board || written.Renames is not { Count: > 0 } renames)
        {
            return;
        }

        var map = new Dictionary<string, string>(renames, StringComparer.OrdinalIgnoreCase);
        foreach (var card in _cards.Values)
        {
            card.Column = map.GetValueOrDefault(card.Column, card.Column);
            for (var i = 0; i < card.Moves.Count; i++)
            {
                var move = card.Moves[i];
                card.Moves[i] = move with { From = map.GetValueOrDefault(move.From, move.From), To = map.GetValueOrDefault(move.To, move.To) };
            }
        }
    }

    private int Position(string column)
    {
        for (var i = 0; i < _columns.Count; i++)
        {
            if (string.Equals(_columns[i], column, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private void Moved(BoardNumbersCard card, string column, LedgerEvent recorded)
    {
        Touch(card, recorded.Envelope.OccurredAt);
        Entered(card, column, recorded);
    }

    private void Reopened(BoardNumbersCard card, string column, LedgerEvent recorded)
    {
        Rescue(card, BoardRescue.MovedBack, recorded.Envelope.Actor, recorded.Envelope.OccurredAt);
        Touch(card, recorded.Envelope.OccurredAt);
        card.Column = column;
    }

    private void Flagged(BoardNumbersCard card, bool handsOff, LedgerEvent recorded)
    {
        if (handsOff && !card.HandsOff)
        {
            Rescue(card, BoardRescue.HandsOff, recorded.Envelope.Actor, recorded.Envelope.OccurredAt);
        }

        card.HandsOff = handsOff;
    }
}
