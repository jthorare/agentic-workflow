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

    private static bool IsFinished(BoardCardViewModel card, IReadOnlyList<string> columns) =>
        card.IsDoneColumn || (columns.Count > 0 && string.Equals(card.Column, columns[^1], StringComparison.OrdinalIgnoreCase));

    // the column the menu's move goes to; a merged card that stands in a finished column has none
    private static string? MenuColumn(BoardCardViewModel card, IReadOnlyList<string> columns) =>
        !card.IsPrMerged ? NextColumn(card.Column, columns)
        : IsFinished(card, columns) ? null
        : FinishedColumn(columns);

    // why: Resume gave its place on the button to the finished column, so it stays here
    private static void AddResumeMenuItem(List<BoardCardQuickAction> items, BoardCardViewModel card, IReadOnlyList<string> columns)
    {
        if (card.AgentEnded && FinishColumn(card, columns) is not null)
        {
            items.Add(ResolveEnded(card));
        }
    }

    private static BoardCardQuickAction ResolveEnded(BoardCardViewModel card) =>
        card.ConversationLost
            ? new BoardCardQuickAction(BoardCardQuickActionKind.Wake, Labels.RailStart, Labels.RailLostBody)
            : new BoardCardQuickAction(BoardCardQuickActionKind.Wake, Labels.RailResume, Labels.RailResumeBody);
}
