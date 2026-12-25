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
        Others(text, board);
        if (board.ProjectGroups is { } pg)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"pg\t{pg.Stale}\t{pg.StaleReason}\n");
            foreach (var g in pg.Groups ?? [])
            {
                _ = text.Append(CultureInfo.InvariantCulture, $"g\t{g.Key}\t{g.Name}\t{g.Url}\t{g.OpenCards}\t{g.DoneCards}\t{g.MergedPrs}\t{g.BlockedDecisions}\t{g.ProofGaps}\t{g.OutstandingRequirements}\t{Joined(g.Cards)}\t{Joined(g.PrOnly)}\t{Joined(g.SessionOnly)}\n");
            }
        }

        return text.ToString();
    }

    /// <summary>The signature of one stored card: two answers with the same one draw the same card.</summary>
    /// <param name="card">The card as served.</param>
    /// <returns>The signature.</returns>
    internal static string Of(BoardCardView card)
    {
        var text = new StringBuilder();
        Card(text, card);
        return text.ToString();
    }

    /// <summary>The signature of one PR-only card.</summary>
    /// <param name="card">The card as served.</param>
    /// <returns>The signature.</returns>
    internal static string Of(BoardPrOnlyCardView card)
    {
        var text = new StringBuilder();
        Card(text, card);
        return text.ToString();
    }

    /// <summary>The signature of one live-session card.</summary>
    /// <param name="card">The card as served.</param>
    /// <returns>The signature.</returns>
    internal static string Of(BoardSessionOnlyCardView card) =>
        $"s\t{card.Id}\t{card.Column}\t{card.Title}\t{card.IssueKey}\t{card.Provider}\t{card.State}\t{card.TmuxBacked}\t{card.Worktree}\t{Joined(card.Sessions)}\t{Joined(card.RexBlocks)}\t{card.Status}\n";

    private static void Cards(StringBuilder text, ComposedBoardView board)
    {
        foreach (var card in board.Cards ?? [])
        {
            Card(text, card);
        }
    }

    private static void Card(StringBuilder text, BoardCardView card)
    {
        var row = card.Card;
        _ = text.Append(CultureInfo.InvariantCulture, $"c\t{row.Id}\t{row.Column}\t{row.Title}\t{row.IssueKey}\t{row.PrimaryPr}\t{row.HandsOff}\t{row.Version}\t{row.AutoMove?.Text}\t{row.Notes}\t{row.Priority}\t{row.Due}\t{row.Labels}\t");
        _ = text.Append(CultureInfo.InvariantCulture, $"{Joined(card.Sessions)}\t{card.WorkingSessions}\t{Joined(card.Worktrees)}\t{Joined(card.RexBlocks)}\t{Joined(card.Decisions)}\t{card.Status}\t{card.PrMerged}\t{card.HadAgent}\t");
        _ = text.Append(CultureInfo.InvariantCulture, $"{card.PartOf}\t{card.Subtasks?.SyncedAt:O}\t{string.Join(';', card.Subtasks?.Children ?? [])}\t");
        Run(text, card.LatestRun);
        Pr(text, card.Pr);
    }

    private static void Card(StringBuilder text, BoardPrOnlyCardView card)
    {
        _ = text.Append(CultureInfo.InvariantCulture, $"p\t{card.Column}\t{Joined(card.Sessions)}\t{card.WorkingSessions}\t{Joined(card.Worktrees)}\t{Joined(card.RexBlocks)}\t{card.Status}\t");
        Pr(text, card.Pr);
    }

    // the cards no stored card stands for: PR-only, session-only and removed ones
    private static void Others(StringBuilder text, ComposedBoardView board)
    {
        foreach (var card in board.PrOnly ?? [])
        {
            Card(text, card);
        }

        foreach (var card in board.SessionOnly ?? [])
        {
            _ = text.Append(Of(card));
        }

        foreach (var card in board.Removed ?? [])
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"r\t{card.Id}\t{card.Title}\t{card.Version}\n");
        }

        _ = text.Append(CultureInfo.InvariantCulture, $"{board.FinishedCount}\n");
        foreach (var card in board.Finished ?? [])
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"f\t{card.Id}\t{card.Title}\t{card.IssueKey}\t{card.Version}\n");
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

        _ = text.Append(CultureInfo.InvariantCulture, $"{run.RunId}\t{run.Workflow}\t{run.Status}\t{run.Error}\t{run.StartedAt}\t{run.EndedAt}\t{run.WaitingQuestion}\t{run.LaunchSession}\t{run.CurrentStepId}\t{run.CurrentStepTitle}\t{run.CurrentStepStartedAt}\t{run.CompletedSteps}\t{run.TotalSteps}\t{run.LastActivityAt}\t{run.StaleAfterSeconds}\t{run.LockWait?.Lock}\t{run.LockWait?.Since}\t{run.BeforeDone}\t{run.MovedSince}\t{run.Recovery}\t{run.Outcome}\t");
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

    private static string Joined(IReadOnlyList<string>? list) => list is null ? string.Empty : string.Join('\t', list);
}
