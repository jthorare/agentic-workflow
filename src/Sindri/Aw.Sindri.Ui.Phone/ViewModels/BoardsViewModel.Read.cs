using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <content>Reading: the board that shows, with the list of boards that its answer brings along.</content>
internal sealed partial class BoardsViewModel
{
    /// <summary>Reads the shown board and the list of boards.</summary>
    /// <returns>The task.</returns>
    internal async Task Load()
    {
        var generation = ++_generation;
        var turn = _snapshots.Turn;
        _boardId ??= _picks.Read().Recent is [var last, ..] ? last : null;
        IsLoading = _board is null;
        var read = await Ask(generation).ConfigureAwait(true);
        if (generation != _generation)
        {
            return;
        }

        if (read.IsError)
        {
            Fail(read.Error);
            return;
        }

        await Take(read.Value, generation, turn).ConfigureAwait(true);
    }

    // One call when the board is known and still there. The list is asked for when none is known, the known one is gone, or its answer came without the list.
    private async Task<Result<BoardsView>> Ask(int generation)
    {
        if (_boardId is not { } shown)
        {
            return await AskList(board: null).ConfigureAwait(true);
        }

        var known = await _api.GetBoard(_address(), shown, CancellationToken.None).ConfigureAwait(true);
        var complete = known.IsError ? known.Error.Kind != ErrorKind.NotFound : known.Value.Boards is not null;
        return complete || generation != _generation ? known : await AskList(known.IsError ? null : known.Value.Board).ConfigureAwait(true);
    }

    private async Task<Result<BoardsView>> AskList(ComposedBoardView? board)
    {
        var listed = await _api.ListBoards(_address(), CancellationToken.None).ConfigureAwait(true);
        return listed.IsError ? listed : new BoardsView(listed.Value.Boards ?? [], board);
    }

    private void Fail(Error error)
    {
        (IsLoading, Problem) = (false, error.Message);
        if (_from is { } at)
        {
            // why: a board drawn from memory may be old, and now nobody can tell
            Kept ??= PhoneLabels.Kept(PhoneTime.Of(_clock).Past(at));
            TellCards();
        }
    }

    // The list, and the board that shows from now on: the known one while the list has it, else the first.
    private async Task Take(BoardsView read, int generation, int turn)
    {
        _all = read.Boards ?? [];
        var isListed = IsListed(_boardId);
        if (_requestedBoard && !isListed)
        {
            (_requestedBoard, _requestedCard, IsLoading) = (false, null, false);
            Problem = "That board is no longer available.";
            return;
        }

        _requestedBoard = false;
        _boardId = isListed ? _boardId : FirstId();
        if (_boardId is not { } id)
        {
            Show(board: null, turn);
            return;
        }

        var shown = string.Equals(read.Board?.Board.Id, id, StringComparison.Ordinal)
            ? read
            : await _api.GetBoard(_address(), id, CancellationToken.None).ConfigureAwait(true);
        if (generation != _generation)
        {
            return;
        }

        if (shown.IsError)
        {
            Fail(shown.Error);
            return;
        }

        Show(shown.Value.Board, turn);
        OpenRequestedCard(generation);
    }

    private bool IsListed(string? board) => _all.Any(b => string.Equals(b.Id, board, StringComparison.Ordinal));

    private string? FirstId() => _all is [var first, ..] ? first.Id : null;

    // A fresh read of the shown board.
    private void Show(ComposedBoardView? board, int turn)
    {
        (IsLoading, Problem, Kept, _from) = (false, null, null, null);
        _read = board is null ? null : new RecentBoard(board, _clock.GetUtcNow());
        if (_read is not null)
        {
            _recent.Put(_read);
            KeepWaiting(_read.Board);
            _picks.Keep(_picks.Read().Opened(_read.Id));
        }

        KeepBoard(turn);
        var before = Shown;
        Redraw();
        if (before is not null && ReferenceEquals(before, Shown))
        {
            ReadShown();
        }
    }
}
