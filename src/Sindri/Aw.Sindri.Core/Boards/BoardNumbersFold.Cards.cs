using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Core.Boards;

/// <summary>The card and pull request events.</summary>
public sealed partial class BoardNumbersFold
{
    private static void CardFolds(Dictionary<string, Func<BoardNumbersFold, LedgerEvent, Error?>> folds)
    {
        folds[EventTypes.BoardCardProofRecorded] = static (f, e) => f.Read<BoardCardProofRecorded>(e, p => f.On(p.Card, c =>
        {
            c.Proof = BoardCardProofSummary.From(p, e.Envelope.OccurredAt);
            f.Touch(c, e.Envelope.OccurredAt);
        }));
        folds[EventTypes.BoardCardProofPolicySet] = static (f, e) => f.Read<BoardCardProofPolicySet>(e, p => f.On(p.Card, c =>
            c.ProofPolicy = new CardProofPolicy(p.Mode, p.Reason, p.ExemptHead, p.Actor, e.Envelope.OccurredAt)));
        folds[EventTypes.BoardCardMerged] = static (f, e) => f.Read<BoardCardMerged>(e, p => f.On(p.Card, c =>
        {
            _ = f._merged.Add(p.Pr);
            f._heads[p.Pr] = p.Head;
            c.Proof = c.Proof?.Merged(p.Head);
        }));
        folds[EventTypes.BoardCardAdded] = static (f, e) => f.Read<BoardCardAdded>(e, p => f.Added(p, e));
        folds[EventTypes.BoardCardUpdated] = static (f, e) => f.Read<BoardCardUpdated>(e, p => f.On(p.Card, c => c.Title = p.Title));
        folds[EventTypes.BoardCardMoved] = static (f, e) => f.Read<BoardCardMoved>(e, p => f.On(p.Card, c => f.Moved(c, p.Column, e)));
        folds[EventTypes.BoardCardReopened] = static (f, e) => f.Read<BoardCardReopened>(e, p => f.On(p.Card, c => f.Reopened(c, p.Column, e)));
        folds[EventTypes.BoardCardPrBound] = static (f, e) => f.Read<BoardCardPrBound>(e, p => f.On(p.Card, c => f.Primary(c, p.PrimaryPr)));
        folds[EventTypes.BoardCardFlagsSet] = static (f, e) => f.Read<BoardCardFlagsSet>(e, p => f.On(p.Card, c => f.Flagged(c, p.HandsOff, e)));
        folds[EventTypes.BoardCardLinked] = static (f, e) => f.Read<BoardCardLinked>(e, p => f.On(p.Card, c => f.Linked(c, p)));
        folds[EventTypes.BoardPrClosed] = static (f, e) => f.Read<BoardPrClosed>(e, p =>
        {
            if (p.Merged == true)
            {
                _ = f._merged.Add(p.Pr);
            }
        });
        folds[EventTypes.BoardPrObserved] = static (f, e) => f.Read<BoardPrObserved>(e, f.Observed);
    }

    private void Observed(BoardPrObserved p)
    {
        var pr = BoardPr.Format(p.Repo, p.Number);
        if (!string.IsNullOrWhiteSpace(p.HeadSha))
        {
            _heads[pr] = p.HeadSha;
        }

        if (string.Equals(p.Kind, "merged", StringComparison.Ordinal))
        {
            _ = _merged.Add(pr);
            if (p.HeadSha is not null && _byPr.TryGetValue(pr, out var cards))
            {
                foreach (var card in cards)
                {
                    card.Proof = card.Proof?.Merged(p.HeadSha);
                }
            }
        }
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
        Primary(card, added.PrimaryPr);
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

    private void Moved(BoardNumbersCard card, string column, LedgerEvent recorded)
    {
        card.Proof = card.Proof?.Moved(card.Column, column, _done, card.PrimaryPr is not null);
        var (from, to, at) = (Position(card.Column), Position(column), recorded.Envelope.OccurredAt);
        if (to >= 0 && to < from)
        {
            Rescue(card, BoardRescue.MovedBack, recorded.Envelope.Actor, at);
        }

        Touch(card, at);
        Entered(card, column, at);
    }

    private void Reopened(BoardNumbersCard card, string column, LedgerEvent recorded)
    {
        card.Proof = card.Proof?.Reopened();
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
