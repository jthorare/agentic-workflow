using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The cards drawn, one per card served (<see cref="BoardHubViewModel"/>, continued): kept, updated in place, or dropped.</summary>
internal sealed partial class BoardHubViewModel
{
    private void PruneRemovedCards(List<BoardCardViewModel> cards)
    {
        foreach (var gone in _cards.Values.Except(cards).ToList())
        {
            if (ReferenceEquals(SelectedCard, gone))
            {
                CloseDetail();
            }

            if (ReferenceEquals(PeekCard, gone))
            {
                ClosePeek();
            }

            _ = _cards.Remove((gone.CardKind, gone.Id));
        }
    }

    // why: two stored cards of one issue are never joined by a guess (issue 5983), so each names the other
    private static void NameTwins(List<BoardCardViewModel> cards)
    {
        var stored = cards.Where(static c => c.CardKind == 0 && c.OfIssue).ToList();
        foreach (var card in cards.Where(static c => !c.OfIssue))
        {
            card.TwinNote = string.Empty;
        }

        foreach (var card in stored)
        {
            var other = card.HasIssue ? stored.Find(c => c != card && string.Equals(c.IssueKey, card.IssueKey, StringComparison.OrdinalIgnoreCase)) : null;
            card.TwinNote = other is null ? string.Empty : Labels.BoardSameIssue(other.Title, other.Column);
        }
    }

    private BoardCardViewModel Card(BoardCardView served) =>
        Drawn((0, served.Card.Id), BoardSignature.Of(served), () => new BoardCardViewModel(served, _ports), card =>
        {
            card.Update(served);
            if (card == SelectedCard)
            {
                TellCard();   // what the open card's own read says is stronger than the board's
            }
        });

    private BoardCardViewModel Card(BoardPrOnlyCardView served) =>
        Drawn((1, served.Pr.Pr), BoardSignature.Of(served), () => new BoardCardViewModel(served, _ports), card => card.Update(served));

    private BoardCardViewModel Card(BoardSessionOnlyCardView served) =>
        Drawn((2, served.Id), BoardSignature.Of(served), () => new BoardCardViewModel(served, _ports), card => card.Update(served));

    // A card already drawn is updated in place, and only when its own answer changed, so its note, its focus and an open popover stay when something else on the board changes.
    private BoardCardViewModel Drawn((int Kind, string Id) key, string signature, Func<BoardCardViewModel> make, Action<BoardCardViewModel> update)
    {
        if (!_cards.TryGetValue(key, out var card))
        {
            _cards[key] = card = make();
        }
        else if (!string.Equals(card.DrawnAs, signature, StringComparison.Ordinal))
        {
            update(card);
        }

        card.DrawnAs = signature;
        return card;
    }
}
