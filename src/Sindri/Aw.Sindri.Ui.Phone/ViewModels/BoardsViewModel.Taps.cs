namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <content>What a tap on a board, a column or a place to move to does.</content>
internal sealed partial class BoardsViewModel
{
    private Task Pick(string board)
    {
        (_boardId, _radar, Gone) = (board, false, CardLabels.Gone);
        Panes.Forget();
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
