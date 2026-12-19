using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Puts on each card of a board its latest live workflow run from the workflow-runs view, so running and failed runs surface directly on the card.</summary>
internal static class CardRuns
{
    /// <summary>Joins the latest live workflow run onto each card whose id appears in a run's trigger payload.</summary>
    /// <param name="board">The composed board.</param>
    /// <param name="views">The views reader.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The board with <see cref="BoardCardView.LatestRun"/> populated where a live run exists.</returns>
    internal static async ValueTask<Result<ComposedBoard>> Join(ComposedBoard board, IViewReader views, CancellationToken cancellationToken)
    {
        if (board.Cards.Count == 0)
        {
            return board;
        }

        var listed = await views.List<WorkflowRunRow>(ViewNames.WorkflowRuns, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var latestByCard = IndexLatest(board.Cards, listed.Value);
        return latestByCard.Count == 0
            ? board
            : board with
            {
                Cards = [.. board.Cards.Select(c => latestByCard.TryGetValue(c.Card.Id.Value, out var run) ? c with { LatestRun = Summarize(run) } : c)],
            };
    }

    private static Dictionary<string, WorkflowRunRow> IndexLatest(IReadOnlyList<BoardCardView> cards, IReadOnlyList<WorkflowRunRow> runs)
    {
        var cardIds = cards.Select(static c => c.Card.Id.Value).ToHashSet(StringComparer.Ordinal);
        var latestByCard = new Dictionary<string, WorkflowRunRow>(StringComparer.Ordinal);
        foreach (var run in runs)
        {
            if (string.Equals(run.Mode, WorkflowRunMode.Test, StringComparison.Ordinal))
            {
                continue;
            }

            if (CardBoundRun.CardOf(run.Trigger) is not { } bound || !cardIds.Contains(bound.Value))
            {
                continue;
            }

            if (!latestByCard.TryGetValue(bound.Value, out var existing) || IsNewer(run, existing))
            {
                latestByCard[bound.Value] = run;
            }
        }

        return latestByCard;
    }

    private static bool IsNewer(WorkflowRunRow candidate, WorkflowRunRow existing)
    {
        var candidateActive = IsActive(candidate.Status);
        var existingActive = IsActive(existing.Status);
        if (candidateActive != existingActive)
        {
            return candidateActive;
        }

        return candidate.StartedAt != existing.StartedAt
            ? candidate.StartedAt > existing.StartedAt
            : candidate.Sequence > existing.Sequence;
    }

    private static bool IsActive(string status) =>
        string.Equals(status, RunWords.Of(WorkflowRunStatus.Running), StringComparison.Ordinal)
        || string.Equals(status, RunWords.Of(WorkflowRunStatus.Waiting), StringComparison.Ordinal)
        || string.Equals(status, RunWords.Of(WorkflowRunStatus.Queued), StringComparison.Ordinal);

    private static BoardCardRunSummary Summarize(WorkflowRunRow run) =>
        new(run.Id, WorkflowSlugOf(run.Id.Value), run.Status, run.Error, run.StartedAt, run.EndedAt);

    private static string WorkflowSlugOf(string runId)
    {
        var at = runId.IndexOf('@', StringComparison.Ordinal);
        return at > 0 ? runId[..at] : runId;
    }
}
