using System.Collections.ObjectModel;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The board picker (<see cref="BoardHubViewModel"/>, continued): with two boards or more, which one the page shows.</summary>
internal sealed partial class BoardHubViewModel
{
    private readonly Dictionary<string, ComposedBoardView> _boardCache = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<BoardBindingRowView>> _bindingsCache = new(StringComparer.Ordinal);

    /// <summary>The boards to pick from, oldest first.</summary>
    public ObservableCollection<BoardChoice> Boards { get; } = [];

    /// <summary>True when there are two boards or more to pick from.</summary>
    public bool ShowsPicker => Boards.Count > 1;

    /// <summary>The board the page shows; picking another reads it. A list that clears its selection picks nothing.</summary>
    public BoardChoice? SelectedBoard
    {
        get => Boards.FirstOrDefault(b => string.Equals(b.Id, _board, StringComparison.Ordinal));
        set
        {
            if (value is not null)
            {
                _ = Pick(value.Id, CancellationToken.None);
            }
        }
    }

#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    /// <summary>The picker's accessible name.</summary>
    public string PickerName => Labels.BoardPicker;
#pragma warning restore CA1822, MA0041

    /// <summary>Shows another board.</summary>
    /// <param name="board">The board's id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that ends when the board is shown.</returns>
    internal Task Pick(string board, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(board);
        _linked = null;
        ForgetMenuAddCard();
        if (string.Equals(board, _board, StringComparison.Ordinal))
        {
            return Task.CompletedTask;
        }

        _board = board;
        SyncSelectedBoardChoice();
        ApplyCachedOrReading(board);
        if (_url is { } url)
        {
            CancelShown();
            _shownCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            CatchUp = CatchUpPick(url, board, _shownCts.Token);
        }

        return CatchUp;
    }

    private void SyncSelectedBoardChoice()
    {
        foreach (var choice in Boards)
        {
            choice.IsSelected = string.Equals(choice.Id, _board, StringComparison.Ordinal);
        }

        ShowSelectedIcon();
        Changed(nameof(SelectedBoard), nameof(CanMakeRexWall), nameof(CanRestoreRexWall));
    }

    private async Task CatchUpPick(Uri url, string board, CancellationToken cancellationToken)
    {
        try
        {
            await ReadOne(url, board, ++_reads, cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // navigated away or picked another board
        }
    }

    private void ApplyCachedOrReading(string board)
    {
        if (_boardCache.TryGetValue(board, out var cached))
        {
            Show(cached);
            if (_bindingsCache.TryGetValue(board, out var cachedBindings))
            {
                ApplyBindings(cachedBindings);
            }

            return;
        }

        Clear();
        (IsReading, IsFailed, IsEmpty, FailedText) = (true, false, false, string.Empty);
    }

    private void PruneBoardCache(List<BoardChoice> choices)
    {
        var live = choices.Select(static c => c.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var stale in _boardCache.Keys.Where(k => !live.Contains(k)).ToList())
        {
            _ = _boardCache.Remove(stale);
            _ = _bindingsCache.Remove(stale);
        }
    }

    // Lists the boards and keeps the picked one, or falls back to the first when it is gone. A board already listed keeps its entry, so an open picker stays open.
    private string? ListBoards(IReadOnlyList<BoardRowView> boards)
    {
        var choices = new List<BoardChoice>();
        foreach (var board in boards)
        {
            var choice = Boards.FirstOrDefault(b => string.Equals(b.Id, board.Id, StringComparison.Ordinal)) ?? new BoardChoice(board.Id);
            choice.Name = ChoiceName(board, boards);
            choice.Repo = BoardText.Clean(board.Repo);
            choice.Icon = BoardText.CleanIcon(board.Icon);
            choices.Add(choice);
        }

        Patch.To(Boards, choices);
        PruneBoardCache(choices);
        PickLinked();
        if (SelectedBoard is null)
        {
            _board = boards.Count > 0 ? boards[0].Id : null;
        }

        foreach (var choice in Boards)
        {
            choice.IsSelected = string.Equals(choice.Id, _board, StringComparison.Ordinal);
        }

        ShowSelectedIcon();
        Changed(nameof(ShowsPicker), nameof(ShowsCompactPicker), nameof(SelectedBoard), nameof(CanMakeRexWall), nameof(CanRestoreRexWall));
        return _board;
    }

    // A default board is named after its repo alone, so two owners' repos can share a name: the repo tells them apart.
    private static string ChoiceName(BoardRowView board, IReadOnlyList<BoardRowView> boards)
    {
        var name = BoardText.Clean(board.Name) is { Length: > 0 } clean ? clean : board.Id;
        var shared = boards.Where(b => string.Equals(b.Name, board.Name, StringComparison.Ordinal)).Skip(1).Any();
        return shared && board.Repo is { Length: > 0 } repo ? name + " · " + BoardText.Clean(repo) : name;
    }
}
