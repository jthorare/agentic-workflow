namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Keeps the live search filter on the board it was typed on (<see cref="BoardHubViewModel"/>, continued).</summary>
internal sealed partial class BoardHubViewModel
{
    private string? _filterBoard;

    private void StartBoard(string board)
    {
        Clear();
        if (_filterBoard is not null && !string.Equals(_filterBoard, board, StringComparison.Ordinal))
        {
            ClearFilter();
        }

        _filterBoard = board;
    }
}
