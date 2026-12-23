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

    // A card already drawn is updated in place, so its note, its focus and an open popover stay when something else on the board changes.
    private BoardCardViewModel Card(BoardCardView served)
    {
        if (!_cards.TryGetValue((0, served.Card.Id), out var card))
        {
            return _cards[(0, served.Card.Id)] = new BoardCardViewModel(served, _ports);
        }

        card.Update(served);
        return card;
    }

    private BoardCardViewModel Card(BoardPrOnlyCardView served)
    {
        if (!_cards.TryGetValue((1, served.Pr.Pr), out var card))
        {
            return _cards[(1, served.Pr.Pr)] = new BoardCardViewModel(served, _ports);
        }

        card.Update(served);
        return card;
    }

    private BoardCardViewModel Card(BoardSessionOnlyCardView served)
    {
        if (!_cards.TryGetValue((2, served.Id), out var card))
        {
            return _cards[(2, served.Id)] = new BoardCardViewModel(served, _ports);
        }

        card.Update(served);
        return card;
    }
}
