namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Board archive / delete actions inside Board Settings (<see cref="BoardHubViewModel"/>, continued).</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>Asks the user to confirm archiving the currently selected board.</summary>
    internal void RequestArchiveBoard()
    {
        if (!CanArchiveBoard)
        {
            return;
        }

        SettingsError = string.Empty;
        SettingsStatus = string.Empty;
        IsArchiveConfirming = true;
    }

    /// <summary>Dismisses the archive confirmation prompt.</summary>
    internal void CancelArchiveBoard() => IsArchiveConfirming = false;

    /// <summary>Archives the active board via POST /sindri/boards/{board}/archive, closes settings, and refreshes to the next board.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when the archive and refresh finish.</returns>
    internal async Task ConfirmArchiveBoardAsync(CancellationToken cancellationToken)
    {
        if (_archivingBoard || _board is not { Length: > 0 } boardId || _url is not { } url)
        {
            return;
        }

        _archivingBoard = true;
        OnChanged(nameof(CanArchiveBoard));
        SettingsError = string.Empty;
        SettingsStatus = string.Empty;
        try
        {
            var archived = await _api.ArchiveBoard(url, boardId, archived: true, cancellationToken).ConfigureAwait(true);
            if (archived.IsError)
            {
                IsArchiveConfirming = false;
                SettingsError = Labels.BoardActionFailed("archive the board", archived.Error);
                return;
            }

            IsArchiveConfirming = false;
            IsSettingsOpen = false;
            _ = _boardCache.Remove(boardId);
            _ = _bindingsCache.Remove(boardId);
            _board = null;
            await Refresh(url, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            _archivingBoard = false;
            OnChanged(nameof(CanArchiveBoard));
        }
    }
}
