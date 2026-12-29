namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <content>What a tap on a board, a column or a place to move to does.</content>
internal sealed partial class BoardsViewModel
{
    /// <summary>Gets the line that says a move is on its way to the computer, or null.</summary>
    public string? MovingLine { get; }

    // why: a tapped board is marked before it is read; one that can't be read gives the mark back to the board on the screen
    private void Failed(string why)
    {
        _missed = _picked ?? _missed;   // a later read that fails too does not forget the tap
        if (_picked is not null)
        {
            (_boardId, _picked) = (_board?.Board.Id, null);
            ShowBoards();
        }

        (IsLoading, Problem) = (false, why);
    }

    private void ShowBoards() => Boards = _all.Count < 2 ? [] : [.. _all.Select(BoardChoiceOf)];

    private Task Pick(string board)
    {
        (_boardId, _picked, Gone) = (board, board, CardLabels.Gone);
        ShowBoards();
        return Load();
    }

    private void Turn(string column)
    {
        (_column, _radar, Gone) = (column, false, CardLabels.Gone);
        Panes.Forget();
        Show();
    }

    private async Task Move(PhoneBoardCard shown, string column)
    {
        if (_moving)
        {
            // why: why the running move didn't count, when that stands there, says more
            Refused.Text ??= CardLabels.StillMoving;
            return;
        }

        if (shown.Facts.Stored is not { } card)
        {
            return;
        }

        _moving = true;
        Refused.Text = null;
        try
        {
            var moved = await _api.MoveBoardCard(_address(), card.Id, column, card.Version, CancellationToken.None).ConfigureAwait(true);
            Refused.Text = moved.IsError ? moved.Error.Message : null;
            Gone = moved.IsError ? GoneNow : CardLabels.Moved(column);
            await Load().ConfigureAwait(true);
        }
        finally
        {
            _moving = false;
            if (string.Equals(Refused.Text, CardLabels.StillMoving, StringComparison.Ordinal))
            {
                Refused.Text = null;
            }
        }
    }
}
