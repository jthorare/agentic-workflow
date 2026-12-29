namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <content>What a tap on a board, a column or a place to move to does.</content>
internal sealed partial class BoardsViewModel
{
    // why: a read can be lost for good, and the phone must not refuse every move after it
    private static readonly TimeSpan HeldFor = TimeSpan.FromSeconds(10);

    private int _moveRead;    // the first read whose board has the last move
    private int _drawnRead;   // the newest read whose board was drawn
    private DateTimeOffset _heldUntil;

    // why: until that board is drawn the card has its old version, and Sindri refuses a move of it
    private bool Held => _moving || (_drawnRead < _moveRead && _clock.GetUtcNow() < _heldUntil);

    /// <summary>Gets the line that says a move is on its way to the computer, or null.</summary>
    public string? MovingLine { get; private set => Set(ref field, value); }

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
        (_boardId, _picked, Gone, MovingLine) = (board, board, CardLabels.Gone, null);
        ShowBoards();
        return Load();
    }

    private void Turn(string column)
    {
        (_column, _radar, Gone, MovingLine) = (column, false, CardLabels.Gone, null);
        Panes.Forget();
        Show();
    }

    private async Task Move(PhoneBoardCard shown, string column)
    {
        if (Held)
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
        (Refused.Text, MovingLine) = (null, CardLabels.Moving);
        try
        {
            var moved = await _api.MoveBoardCard(_address(), card.Id, column, card.Version, CancellationToken.None).ConfigureAwait(true);
            // why: the line is about the move only; the read after it is not waited for
            MovingLine = null;
            Refused.Text = moved.IsError ? CardLabels.NotMoved(shown.Facts.Title, moved.Error.Message) : null;
            Gone = moved.IsError ? GoneNow : CardLabels.Moved(column);
            if (!moved.IsError)
            {
                (_moveRead, _heldUntil) = (_generation + 1, _clock.GetUtcNow() + HeldFor);
            }

            await Load().ConfigureAwait(true);
        }
        finally
        {
            _moving = false;
            Free();
        }
    }

    private void Drawn(int read)
    {
        _drawnRead = read;
        Free();
    }

    // Takes "still moving" back as soon as the next tap would count.
    private void Free()
    {
        if (!Held && string.Equals(Refused.Text, CardLabels.StillMoving, StringComparison.Ordinal))
        {
            Refused.Text = null;
        }
    }
}
