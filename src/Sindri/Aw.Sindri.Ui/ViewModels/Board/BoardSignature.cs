using System.Globalization;
using System.Text;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>
/// Everything of a board's answer that the board draws, as one string in the answer's order: two answers with the same signature draw the same board, so an event
/// that changed nothing on it redraws nothing, and an open popover and the focus stay.
/// </summary>
internal static class BoardSignature
{
    /// <summary>The signature of a board.</summary>
    /// <param name="board">The board as served.</param>
    /// <returns>The signature.</returns>
    internal static string Of(ComposedBoardView board)
    {
        var text = new StringBuilder();
        _ = text.Append(CultureInfo.InvariantCulture, $"{board.Board.Id}\n{board.Board.Name}\n{board.Board.Repo}\n{board.Board.ProjectKey}\n{board.Board.AutoMove}\n{board.Board.Assignee?.WorkspaceKey}\n{board.Board.SyncedAt:O}\n{board.Saved?.Count ?? 0}\n{Joined(board.Board.Columns)}\n{board.LeftBehind}\n");
        Source(text, board.Github);
        Cards(text, board);
        PrOnly(text, board);
        SessionOnly(text, board);
        Removed(text, board);
        return text.ToString();
    }

    private static void Cards(StringBuilder text, ComposedBoardView board)
    {
        foreach (var card in board.Cards ?? [])
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"c\t{card.Card.Id}\t{card.Card.Column}\t{card.Card.Title}\t{card.Card.IssueKey}\t{card.Card.HandsOff}\t{card.Card.Version}\t{card.Card.AutoMove?.Text}\t{Joined(card.Sessions)}\t{Joined(card.Worktrees)}\t{Joined(card.RexBlocks)}\t{Joined(card.Decisions)}\t");
            Run(text, card.LatestRun);
            Pr(text, card.Pr);
        }
    }

    private static void PrOnly(StringBuilder text, ComposedBoardView board)
    {
        foreach (var card in board.PrOnly ?? [])
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"p\t{card.Column}\t{Count(card.Sessions)}\t{Joined(card.Worktrees)}\t{Joined(card.RexBlocks)}\t");
            Pr(text, card.Pr);
        }
    }

    private static void SessionOnly(StringBuilder text, ComposedBoardView board)
    {
        foreach (var card in board.SessionOnly ?? [])
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"s\t{card.Id}\t{card.Column}\t{card.Title}\t{card.IssueKey}\t{card.Provider}\t{card.State}\t{card.TmuxBacked}\t{card.Worktree}\t{Joined(card.Sessions)}\t{Joined(card.RexBlocks)}\n");
        }
    }

    private static void Removed(StringBuilder text, ComposedBoardView board)
    {
        foreach (var card in board.Removed ?? [])
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"r\t{card.Id}\t{card.Title}\t{card.Version}\n");
        }
    }

    private static void Source(StringBuilder text, BoardSourceView? source) =>
        _ = source is null ? text.Append("-\n") : text.Append(CultureInfo.InvariantCulture, $"{source.Usable}\t{source.LastCode}\n");

    private static void Run(StringBuilder text, BoardCardRunSummaryView? run)
    {
        if (run is null)
        {
            _ = text.Append("-\t");
            return;
        }

        _ = text.Append(CultureInfo.InvariantCulture, $"{run.RunId}\t{run.Workflow}\t{run.Status}\t{run.Error}\t{run.StartedAt}\t{run.EndedAt}\t{run.WaitingQuestion}\t{run.LaunchSession}\t{run.CurrentStepId}\t{run.CurrentStepTitle}\t{run.CurrentStepStartedAt}\t{run.CompletedSteps}\t{run.TotalSteps}\t{run.LastActivityAt}\t{run.StaleAfterSeconds}\t{run.LockWait?.Lock}\t{run.LockWait?.Since}\t");
        if (run.Steps is { Count: > 0 } steps)
        {
            foreach (var step in steps)
            {
                _ = text.Append(CultureInfo.InvariantCulture, $"{step.Id}:{step.Title}:{step.Status}:{step.StartedAt}:{step.EndedAt}:{step.Seconds};");
            }
        }

        _ = text.Append('\t');
    }

    private static void Pr(StringBuilder text, BoardPrStatusView? pr) =>
        _ = pr is null ? text.Append('\n') : text.Append(CultureInfo.InvariantCulture, $"{pr.Pr}\t{pr.Title}\t{pr.Author}\t{pr.Url}\t{pr.Draft}\t{pr.Review}\t{pr.Ci}\t{pr.Conflict}\t{pr.Radar}\t{pr.Additions}\t{pr.Deletions}\n");

    private static int Count(IReadOnlyList<string>? list) => list?.Count ?? 0;

    private static string Joined(IReadOnlyList<string>? list) => list is null ? string.Empty : string.Join('\t', list);
}
