namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What a card whose pull request is merged offers (<see cref="BoardCardQuickActionResolver"/>, continued; issue 7012): the finished column, never the next one.</summary>
internal static partial class BoardCardQuickActionResolver
{
    // why: finished work goes to the finished column before anything else, except past an open question
    private static string? FinishColumn(BoardCardViewModel card, IReadOnlyList<string> columns) =>
        card.IsPrMerged && !card.HasWaitingQuestion && !IsFinished(card, columns) ? FinishedColumn(columns) : null;

    // the same two rules as Sindri's own move of a merged card (BoardDoneColumn.Of and Finished), so the button and Auto-move never pick two columns
    private static string? FinishedColumn(IReadOnlyList<string> columns) =>
        columns.FirstOrDefault(static c => string.Equals(c, "Done", StringComparison.OrdinalIgnoreCase)) ?? (columns.Count > 0 ? columns[^1] : null);

    // why: a finished card's button is never Resume, so a second press of the move that finished it brings no agent back (issue 7038); the menu has Resume.
    // A workflow on that button may still have a step that runs an agent
    private static bool ResumesFirst(BoardCardViewModel card, IReadOnlyList<string> columns) => card.AgentEnded && !IsFinished(card, columns);

    /// <summary>
    /// True when the card's work is finished: it stands in a column that is named so, or in the last one with its pull request merged or closed. The last column alone says nothing: it can be
    /// one for work, or one that only a card names, which the board draws at the end.
    /// </summary>
    /// <param name="card">The board card.</param>
    /// <param name="columns">The board's columns, in order.</param>
    /// <returns>True for finished work.</returns>
    internal static bool IsFinished(BoardCardViewModel card, IReadOnlyList<string> columns) =>
        card.IsDoneColumn || ((card.IsPrMerged || card.IsPrClosed) && columns.Count > 0 && string.Equals(card.Column, columns[^1], StringComparison.OrdinalIgnoreCase));

    // the column the menu's move goes to; a merged card that stands in a finished column has none
    private static string? MenuColumn(BoardCardViewModel card, IReadOnlyList<string> columns) =>
        !card.IsPrMerged ? NextColumn(card.Column, columns)
        : IsFinished(card, columns) ? null
        : FinishedColumn(columns);

    // why: Resume is not on the button of a finished card or in front of the finished column, so it stays here, unless it would be refused
    private static void AddResumeMenuItem(List<BoardCardQuickAction> items, BoardCardViewModel card, IReadOnlyList<string> columns)
    {
        if (card.AgentEnded && (IsFinished(card, columns) || FinishColumn(card, columns) is not null) && ResolveEnded(card) is { } resume)
        {
            items.Add(resume);
        }
    }
}
