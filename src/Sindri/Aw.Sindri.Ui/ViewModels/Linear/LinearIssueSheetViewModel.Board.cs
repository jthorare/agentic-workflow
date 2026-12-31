using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Linear;

internal sealed partial class LinearIssueSheetViewModel
{
    /// <summary>The boards that accept a card added by hand.</summary>
    public IReadOnlyList<BoardRowView> BoardChoices
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasBoardChoices));
        }
    } = [];

    /// <summary>True when board choices are shown.</summary>
    public bool HasBoardChoices => BoardChoices.Count > 0;

    /// <summary>The outcome or error from adding the ticket to a board.</summary>
    public string BoardNote
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasBoardNote));
        }
    } = string.Empty;

    /// <summary>True when <see cref="BoardNote"/> has text.</summary>
    public bool HasBoardNote => BoardNote.Length > 0;

    /// <summary>The "Add to board" button's text.</summary>
#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    public string AddToBoardText => Labels.LinearAddToBoard;
#pragma warning restore CA1822, MA0041

    internal async Task ListBoardsForIssue(CancellationToken cancellationToken)
    {
        if (!IsShown || CurrentUrl() is not { } url)
        {
            return;
        }

        var key = Key;
        var result = await Api.ListBoards(url, cancellationToken).ConfigureAwait(true);
        if (!string.Equals(Key, key, StringComparison.Ordinal))
        {
            return;
        }

        if (result.IsError)
        {
            BoardNote = Labels.LinearBoardFailed(result.Error);
            return;
        }

        var boards = (result.Value.Boards ?? []).Where(static b => b.Assignee is null).ToArray();
        BoardChoices = boards;
        BoardNote = boards.Length == 0 ? Labels.LinearNoBoard : string.Empty;
    }

    internal async Task AddToBoard(BoardRowView board, CancellationToken cancellationToken)
    {
        if (!IsShown || CurrentUrl() is not { } url)
        {
            return;
        }

        var key = Key;
        var column = board.Columns?.FirstOrDefault(static c => string.Equals(c, "To Do", StringComparison.OrdinalIgnoreCase));
        var result = await Api.AddBoardCard(url, new AddBoardCardBody(board.Id, key, column, TitleMayNameIssue: true), cancellationToken).ConfigureAwait(true);
        if (!string.Equals(Key, key, StringComparison.Ordinal))
        {
            return;
        }

        if (result.IsError)
        {
            BoardNote = Labels.LinearBoardFailed(result.Error);
            return;
        }

        BoardChoices = [];
        var placedColumn = result.Value.Card?.Column ?? column ?? "To Do";
        BoardNote = Labels.LinearOnBoard(key, placedColumn, board.Name);
    }

    private void ResetBoardChoices()
    {
        BoardChoices = [];
        BoardNote = string.Empty;
    }
}
