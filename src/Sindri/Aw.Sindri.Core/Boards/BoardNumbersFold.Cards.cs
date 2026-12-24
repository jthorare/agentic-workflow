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
        folds[EventTypes.BoardCardAdded] = static (f, e) => f.Read<BoardCardAdded>(e, p => f.Added(p, e));
        folds[EventTypes.BoardCardUpdated] = static (f, e) => f.Read<BoardCardUpdated>(e, p => f.On(p.Card, c => c.Title = p.Title));
        folds[EventTypes.BoardCardMoved] = static (f, e) => f.Read<BoardCardMoved>(e, p => f.On(p.Card, c => f.Moved(c, p.Column, p.Archived, e)));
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
        Entered(card, added.Column, recorded.Envelope.OccurredAt);
    }

    private void Entered(BoardNumbersCard card, string column, DateTimeOffset at)
    {
        var done = string.Equals(column, _done, StringComparison.OrdinalIgnoreCase);
        card.EnteredDone |= done && !string.Equals(card.Column, column, StringComparison.OrdinalIgnoreCase) && Inside(at);
        card.Column = column;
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

    private void Moved(BoardNumbersCard card, string column, bool settled, LedgerEvent recorded)
    {
        var (from, to, at) = (Position(card.Column), Position(column), recorded.Envelope.OccurredAt);
        if (to >= 0 && to < from)
        {
            Rescue(card, BoardRescue.MovedBack, recorded.Envelope.Actor, at);
        }

        Touch(card, at);
        Entered(card, column, at);
        card.Settled |= settled && string.Equals(column, _done, StringComparison.OrdinalIgnoreCase);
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
