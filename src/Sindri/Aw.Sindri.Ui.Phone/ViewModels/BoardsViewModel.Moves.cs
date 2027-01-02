using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <content>Moving a card. It stands in its new column from the tap on. A move is sent once per tap, and the board is read again whatever came back.</content>
internal sealed partial class BoardsViewModel
{
    private readonly Dictionary<string, string> _moves = new(StringComparer.Ordinal);   // the moves under way: the card and its new column

    private async Task Move(PhoneBoardCard shown, string column)
    {
        if (Kept is not null || _read is not { Id: var board } || shown.Facts.Stored is not { } card || !_moves.TryAdd(card.Id, column))
        {
            return;
        }

        (Refused.Text, Gone) = (null, CardLabels.Moved(column));
        Redraw();
        var moved = await _api.MoveBoardCard(_address(), card.Id, column, card.Version, CancellationToken.None).ConfigureAwait(true);
        _ = _moves.Remove(card.Id);
        Refused.Text = moved.IsError ? moved.Error.Message : null;
        if (_read is not { } read || !string.Equals(board, read.Id, StringComparison.Ordinal))
        {
            _recent.Forget(board);   // why: it still has the card where it was
            return;
        }

        if (moved.IsError)
        {
            Gone = GoneNow;
        }
        else
        {
            _read = read with { Board = Moved(read.Board, card.Id, column, moved.Value.Card?.Version) };
            _recent.Put(_read);
        }

        Redraw();
        await Load().ConfigureAwait(true);
    }

    // why: a read that began before a move ended still has the card in its old column
    private ComposedBoardView Moved(ComposedBoardView board) =>
        _moves.Aggregate(board, static (at, move) => Moved(at, move.Key, move.Value, version: null));

    private static ComposedBoardView Moved(ComposedBoardView board, string card, string column, long? version) => board with
    {
        Cards = board.Cards is not { } cards ? null
            : [.. cards.Select(c => string.Equals(c.Card.Id, card, StringComparison.Ordinal)
                ? c with { Card = c.Card with { Column = column, Version = version ?? c.Card.Version } }
                : c)],
    };
}
