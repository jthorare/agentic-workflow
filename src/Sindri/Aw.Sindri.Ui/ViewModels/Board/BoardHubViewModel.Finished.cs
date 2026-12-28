using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The fold "Finished (N)" of the cards cleanup archived, with Reopen (<see cref="BoardHubViewModel"/>, continued; issue 5999).</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>The drawn board's finished cards.</summary>
    internal BoardFinishedViewModel Finished => field ??= new BoardFinishedViewModel(ReopenFinishedAsync, ReadMoreFinishedAsync);

    private Task<Result<BoardsView>> ReadBoard(Uri url, string board, CancellationToken cancellationToken) =>
        Finished.Take == BoardFinishedViewModel.Shown ? _api.GetBoard(url, board, cancellationToken) : _api.GetBoard(url, board, Finished.Take, cancellationToken);

    // the fold sits under the cards of the column where finished work ends up: the last Done column, else the last column
    private void ShowFinished(ComposedBoardView composed)
    {
        Finished.Show(composed.Finished ?? [], composed.FinishedCount, _clock.GetUtcNow());
        var home = composed.FinishedCount > 0 ? Columns.LastOrDefault(static c => c.IsDone) ?? Columns.LastOrDefault() : null;
        foreach (var column in Columns)
        {
            column.Finished = ReferenceEquals(column, home) ? Finished : null;
        }
    }

    // another board, or none: the fold starts closed
    private void ClearFinished() => Finished.Clear();

    private async Task ReopenFinishedAsync(BoardFinishedCard card, CancellationToken cancellationToken)
    {
        if (_url is not { } url)
        {
            return;
        }

        // why: the restore write puts the card back in its column, and turns hands-off on when its issue is closed, so cleanup doesn't take it straight off again
        var board = _board;
        var reopened = await _api.SetBoardCardArchived(url, card.Id, archived: false, card.Version > 0 ? card.Version : null, cancellationToken).ConfigureAwait(true);
        await Refresh(url, cancellationToken).ConfigureAwait(true);
        if (reopened.IsError && string.Equals(board, _board, StringComparison.Ordinal))
        {
            Finished.Refused(card.Id, Labels.BoardActionFailed("reopen the card", reopened.Error));
        }
    }

    private Task ReadMoreFinishedAsync(CancellationToken cancellationToken) => _url is { } url ? Refresh(url, cancellationToken) : Task.CompletedTask;
}
