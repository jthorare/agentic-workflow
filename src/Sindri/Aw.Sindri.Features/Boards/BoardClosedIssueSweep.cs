using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Clears finished cards off the boards, as part of the 'board-pr-sweep' tick. A card whose tracker issue (GitHub or Linear) is closed moves to the board's Done column, and a
/// finished card on which nothing happened for a day is archived where it stands (<see cref="BoardRestingCards"/>), whoever moved it. Archiving deletes nothing and stops nothing:
/// the card stays in the ledger, 'sindri board card reopen' brings it back, and a Linear sync leaves it archived. Each write runs under
/// <see cref="ICardAutomationGate.Automated"/>. A hands-off card and a card with an active workflow run are left untouched.
/// </summary>
/// <param name="views">The boards, the cards, their session links and the workflow runs.</param>
/// <param name="issues">Which tracker issues are closed.</param>
/// <param name="cards">Moves and archives the cards.</param>
/// <param name="gate">The per-card lock.</param>
/// <param name="resting">Which finished cards can go.</param>
internal sealed class BoardClosedIssueSweep(IViewReader views, IClosedIssueIndex issues, IBoardCards cards, ICardAutomationGate gate, BoardRestingCards resting)
{
    public async ValueTask<Result<int>> Run(CancellationToken cancellationToken)
    {
        var local = await LocalWork.Read(views, cancellationToken).ConfigureAwait(false);
        if (local.IsError)
        {
            return local.Error;
        }

        var ran = await views.List<WorkflowRunRow>(ViewNames.WorkflowRuns, cancellationToken).ConfigureAwait(false);
        if (ran.IsError)
        {
            return ran.Error;
        }

        var candidates = await Candidates(local.Value.Cards, ran.Value, cancellationToken).ConfigureAwait(false);
        if (candidates.IsError)
        {
            return candidates.Error;
        }

        var closed = await ClosedKeys(candidates.Value, cancellationToken).ConfigureAwait(false);
        if (closed.IsError)
        {
            return closed.Error;
        }

        var finished = candidates.Value.Where(c => IsFinished(c, closed.Value)).Select(static c => c.Card).ToList();
        var rested = await resting.Find(finished, local.Value, ran.Value, cancellationToken).ConfigureAwait(false);
        return rested.IsError ? rested.Error : await Clear(candidates.Value, closed.Value, rested.Value, cancellationToken).ConfigureAwait(false);
    }

    private static string? Key(BoardCardRow card) => string.IsNullOrWhiteSpace(card.IssueKey) ? null : card.IssueKey.Trim();

    private static bool IsClosed(BoardCardRow card, IReadOnlySet<string> closed) => Key(card) is { } key && closed.Contains(key);

    // why: a board's last column may have any name, so there only a closed issue says the card is finished
    private static bool IsFinished(Candidate candidate, IReadOnlySet<string> closed) =>
        BoardDoneColumn.Is(candidate.Card.Column)
        || (IsClosed(candidate.Card, closed) && string.Equals(candidate.Card.Column, BoardDoneColumn.Of(candidate.Board.Columns), StringComparison.OrdinalIgnoreCase));

    // where a card goes now and whether it is archived there; null when it stays as it is
    private static (string Column, bool Archive)? Next(Candidate candidate, IReadOnlySet<string> closed, IReadOnlySet<BoardCardId> rested)
    {
        var (card, board) = candidate;
        var done = BoardDoneColumn.Of(board.Columns);
        if (!IsFinished(candidate, closed))
        {
            return IsClosed(card, closed) && done is not null ? (done, false) : null;
        }

        return rested.Contains(card.Id) && (BoardCardRules.Column(board.Columns, card.Column) ?? done) is { } column ? (column, true) : null;
    }

    private async ValueTask<Result<List<Candidate>>> Candidates(IReadOnlyList<BoardCardRow> all, IReadOnlyList<WorkflowRunRow> ran, CancellationToken cancellationToken)
    {
        var allBoards = await views.List<BoardRow>(ViewNames.Boards, cancellationToken).ConfigureAwait(false);
        if (allBoards.IsError)
        {
            return allBoards.Error;
        }

        var active = ran.Where(static r => IsActive(r.Status)).Select(static r => CardBoundRun.CardOf(r.Trigger)).ToHashSet();
        var boards = allBoards.Value.Where(static b => !b.Archived && b.Assignee is null).ToDictionary(static b => b.Id);
        return all
            .Where(c => !c.Archived && !c.HandsOff && boards.ContainsKey(c.Board) && !active.Contains(c.Id))
            .Select(c => new Candidate(c, boards[c.Board]))
            .ToList();
    }

    private async ValueTask<Result<IReadOnlySet<string>>> ClosedKeys(List<Candidate> candidates, CancellationToken cancellationToken)
    {
        // why: a card in Done is finished whatever its issue says, so the tracker is asked only about the others
        List<BoardIssueRef> refs =
        [
            .. candidates
                .Where(static c => !BoardDoneColumn.Is(c.Card.Column))
                .Select(static c => Key(c.Card) is { } key ? new BoardIssueRef(key, c.Board.Repo) : null)
                .OfType<BoardIssueRef>()
                .Distinct(),
        ];
        return refs.Count == 0
            ? Results.Success<IReadOnlySet<string>>(new HashSet<string>(StringComparer.Ordinal))
            : await issues.Closed(refs, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<int>> Clear(List<Candidate> candidates, IReadOnlySet<string> closed, IReadOnlySet<BoardCardId> rested, CancellationToken cancellationToken)
    {
        var cleared = 0;
        foreach (var candidate in candidates)
        {
            if (Next(candidate, closed, rested) is not { } next)
            {
                continue;
            }

            var moved = await Write(candidate.Card, next.Column, next.Archive, cancellationToken).ConfigureAwait(false);
            if (moved.IsError && !IsLater(moved.Error))
            {
                return moved.Error;
            }

            cleared += moved.IsSuccess && moved.Value.Changed ? 1 : 0;
        }

        return cleared;
    }

    // why: the decision is about the card as it was read. A details edit keeps the version, so the time counts too; the next tick decides again
    private ValueTask<Result<BoardCardWritten>> Write(BoardCardRow card, string column, bool archive, CancellationToken cancellationToken) =>
        gate.Automated(
            card.Id,
            (fresh, ct) => fresh.Archived || fresh.Version != card.Version || fresh.UpdatedAt != card.UpdatedAt
                ? ValueTask.FromResult(Results.Success(new BoardCardWritten(fresh, Sequence: null, Changed: false)))
                : cards.Move(new BoardCardMoving(card.Id, column, card.Version, Automated: true) { Archive = archive }, ct),
            cancellationToken);

    // the owner took the card over, or another writer changed it, since the read
    private static bool IsLater(Error error) =>
        string.Equals(error.Code, SindriErrors.CardHandsOff.Code, StringComparison.Ordinal) || string.Equals(error.Code, SindriErrors.CardConflict.Code, StringComparison.Ordinal);

    private static bool IsActive(string status) =>
        string.Equals(status, RunWords.Of(WorkflowRunStatus.Running), StringComparison.Ordinal)
        || string.Equals(status, RunWords.Of(WorkflowRunStatus.Waiting), StringComparison.Ordinal)
        || string.Equals(status, RunWords.Of(WorkflowRunStatus.Queued), StringComparison.Ordinal);

    private sealed record Candidate(BoardCardRow Card, BoardRow Board);
}
