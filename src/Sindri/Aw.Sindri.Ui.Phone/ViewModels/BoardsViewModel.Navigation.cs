namespace Aw.Sindri.Ui.Phone.ViewModels;

internal sealed partial class BoardsViewModel
{
    internal void Request(string boardId, string? cardId)
    {
        _generation++;
        _requestedBoard = true;
        (_boardId, _requestedCard, _radar) = (boardId, cardId, false);
        EndSearch();
        _wantsKanban = _wantsKanban && cardId is null;
        Panes.Forget();
    }

    private void OpenRequestedCard(int generation)
    {
        if (generation == _generation && _requestedCard is { } id && Problem is null)
        {
            _requestedCard = null;
            if (_board?.Cards?.FirstOrDefault(c => string.Equals(c.Card.Id, id, StringComparison.Ordinal)) is { } found)
            {
                Turn(found.Card.Column);
                Panes.Seek(id);
            }
            else
            {
                Problem = "That card is no longer on this board.";
            }
        }
    }
}
