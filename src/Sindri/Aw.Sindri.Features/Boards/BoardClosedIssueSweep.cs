using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Auto-cleans board cards whose underlying tracker issue (GitHub or Linear) is closed, as part of the 'board-pr-sweep' tick:
/// moves each matching card to the board's terminal column (Done or last column) with <c lang="text">Archive = true</c> under
/// <see cref="ICardAutomationGate.Automated"/>. Hands-off cards and cards with active workflow runs are left untouched.
/// </summary>
internal sealed class BoardClosedIssueSweep(IViewReader views, IClosedIssueIndex issues, IBoardCards cards, ICardAutomationGate gate)
{
    public async ValueTask<Result<int>> Run(CancellationToken cancellationToken)
    {
        var allCards = await views.List<BoardCardRow>(ViewNames.BoardCards, cancellationToken).ConfigureAwait(false);
        if (allCards.IsError)
        {
            return allCards.Error;
        }

        var allBoards = await views.List<BoardRow>(ViewNames.Boards, cancellationToken).ConfigureAwait(false);
        if (allBoards.IsError)
        {
            return allBoards.Error;
        }

        var activeRunCards = await ActiveRunCards(cancellationToken).ConfigureAwait(false);
        if (activeRunCards.IsError)
        {
            return activeRunCards.Error;
        }

        var boardsById = allBoards.Value.Where(static b => !b.Archived && b.Assignee is null).ToDictionary(static b => b.Id);
        var candidates = CandidatesOf(allCards.Value, activeRunCards.Value);
        if (candidates.Count == 0)
        {
            return 0;
        }

        var refs = BuildRefs(candidates, boardsById);
        var closed = await issues.Closed(refs, cancellationToken).ConfigureAwait(false);
        return closed.IsError || closed.Value.Count == 0
            ? closed.IsError ? closed.Error : 0
            : await ArchiveClosed(candidates, boardsById, closed.Value, cancellationToken).ConfigureAwait(false);
    }

    private static List<BoardCardRow> CandidatesOf(IReadOnlyList<BoardCardRow> allCards, HashSet<string> activeRunCards) =>
        [.. allCards.Where(c => !c.Archived && !c.HandsOff && !string.IsNullOrWhiteSpace(c.IssueKey) && !activeRunCards.Contains(c.Id.Value))];

    private static List<BoardIssueRef> BuildRefs(List<BoardCardRow> candidates, Dictionary<Core.Ids.BoardId, BoardRow> boardsById) =>
        [.. candidates
            .Select(c => new BoardIssueRef(c.IssueKey!.Trim(), boardsById.TryGetValue(c.Board, out var board) ? board.Repo : null))   // why: filtered by !string.IsNullOrWhiteSpace(c.IssueKey) above
            .Distinct()];

    private async ValueTask<Result<int>> ArchiveClosed(
        List<BoardCardRow> candidates,
        Dictionary<Core.Ids.BoardId, BoardRow> boardsById,
        IReadOnlySet<string> closedKeys,
        CancellationToken cancellationToken)
    {
        var archived = 0;
        foreach (var card in candidates)
        {
            if (card.IssueKey is not { Length: > 0 } key || !closedKeys.Contains(key.Trim()) || !boardsById.TryGetValue(card.Board, out var board))
            {
                continue;
            }

            var done = DoneColumn(board.Columns);
            if (done is null)
            {
                continue;
            }

            var moved = await gate.Automated(
                card.Id,
                (fresh, ct) => fresh.Archived
                    ? ValueTask.FromResult(Results.Success(new BoardCardWritten(fresh, Sequence: null, Changed: false)))
                    : cards.Move(new BoardCardMoving(card.Id, done, Version: null, Automated: true) { Archive = true }, ct),
                cancellationToken).ConfigureAwait(false);
            if (moved.IsError)
            {
                if (string.Equals(moved.Error.Code, SindriErrors.CardHandsOff.Code, StringComparison.Ordinal))
                {
                    continue;
                }

                return moved.Error;
            }

            if (moved.Value.Changed)
            {
                archived++;
            }
        }

        return archived;
    }

    private async ValueTask<Result<HashSet<string>>> ActiveRunCards(CancellationToken cancellationToken)
    {
        var runs = await views.List<WorkflowRunRow>(ViewNames.WorkflowRuns, cancellationToken).ConfigureAwait(false);
        if (runs.IsError)
        {
            return runs.Error;
        }

        var active = new HashSet<string>(StringComparer.Ordinal);
        foreach (var run in runs.Value)
        {
            if (IsActive(run.Status) && CardBoundRun.CardOf(run.Trigger) is { } cardId)
            {
                _ = active.Add(cardId.Value);
            }
        }

        return active;
    }

    private static bool IsActive(string status) =>
        string.Equals(status, RunWords.Of(WorkflowRunStatus.Running), StringComparison.Ordinal)
        || string.Equals(status, RunWords.Of(WorkflowRunStatus.Waiting), StringComparison.Ordinal)
        || string.Equals(status, RunWords.Of(WorkflowRunStatus.Queued), StringComparison.Ordinal);

    private static string? DoneColumn(IReadOnlyList<string> columns) =>
        columns.FirstOrDefault(static c => string.Equals(c, "Done", StringComparison.OrdinalIgnoreCase))
        ?? (columns.Count > 0 ? columns[^1] : null);
}
