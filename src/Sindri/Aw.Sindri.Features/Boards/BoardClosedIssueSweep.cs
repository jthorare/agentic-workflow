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
/// <param name="merged">Which cards' pull requests merged (issue 6811).</param>
internal sealed class BoardClosedIssueSweep(IViewReader views, IClosedIssueIndex issues, IBoardCards cards, ICardAutomationGate gate, BoardRestingCards resting, MergedCards? merged = null)
{
    public ValueTask<Result<int>> Run(CancellationToken cancellationToken) => Run(new(StringComparer.OrdinalIgnoreCase), cancellationToken);

    public async ValueTask<Result<int>> Run(Dictionary<string, Result<RepoHeads?>> read, CancellationToken cancellationToken)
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

        var closed = await ClosedCards(candidates.Value, cancellationToken).ConfigureAwait(false);
        if (closed.IsError)
        {
            return closed.Error;
        }

        if (merged is not null)
        {
            closed = await WithPulls(candidates.Value, closed.Value, local.Value, read, cancellationToken).ConfigureAwait(false);
            if (closed.IsError)
            {
                return closed.Error;
            }
        }

        var finished = candidates.Value.Where(c => IsFinished(c, closed.Value)).Select(static c => c.Card).ToList();
        var rested = await resting.Find(finished, local.Value, ran.Value, cancellationToken).ConfigureAwait(false);
        return rested.IsError ? rested.Error : await Clear(candidates.Value, closed.Value, rested.Value, cancellationToken).ConfigureAwait(false);
    }

    // a closed issue waits for the card's open pull request, and a merged pull request finishes a card too
    private async ValueTask<Result<IReadOnlySet<BoardCardId>>> WithPulls(
        List<Candidate> candidates, IReadOnlySet<BoardCardId> closed, LocalWork local, Dictionary<string, Result<RepoHeads?>> read, CancellationToken cancellationToken)
    {
        List<(BoardCardRow Card, BoardRow Board)> pairs = [.. candidates.Select(static c => (c.Card, c.Board))];
        // why: the caller checked it is there
        var free = await merged!.WithoutOpenPull(closed, pairs, read, cancellationToken).ConfigureAwait(false);
        // why: the same
        var done = free.IsError ? free.Error : await merged!.Finished(pairs, local, read, cancellationToken).ConfigureAwait(false);
        return done.IsError ? done.Error : new HashSet<BoardCardId>([.. free.Value, .. done.Value]);
    }

    private static string? Key(BoardCardRow card) => string.IsNullOrWhiteSpace(card.IssueKey) ? null : card.IssueKey.Trim();

    private static bool IsClosed(BoardCardRow card, IReadOnlySet<BoardCardId> closed) => closed.Contains(card.Id);

    // why: a board's last column may have any name, so there only a closed issue says the card is finished
    private static bool IsFinished(Candidate candidate, IReadOnlySet<BoardCardId> closed) =>
        BoardDoneColumn.Is(candidate.Card.Column)
        || (IsClosed(candidate.Card, closed) && string.Equals(candidate.Card.Column, BoardDoneColumn.Of(candidate.Board.Columns), StringComparison.OrdinalIgnoreCase));

    // where a card goes now and whether it is archived there; null when it stays as it is
    private static (string Column, bool Archive)? Next(Candidate candidate, IReadOnlySet<BoardCardId> closed, IReadOnlySet<BoardCardId> rested)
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

        var active = ran.Where(static r => RunWords.IsActive(r.Status)).Select(static r => CardBoundRun.CardOf(r.Trigger)).ToHashSet();
        var boards = allBoards.Value.Where(static b => !b.Archived && b.Assignee is null).ToDictionary(static b => b.Id);
        return all
            .Where(c => !c.Archived && !c.HandsOff && boards.ContainsKey(c.Board) && !active.Contains(c.Id))
            .Select(c => new Candidate(c, boards[c.Board]))
            .ToList();
    }

    // the cards whose issue is closed. Asked one repo at a time: '#5' of one repo says nothing about '#5' of another
    private async ValueTask<Result<IReadOnlySet<BoardCardId>>> ClosedCards(List<Candidate> candidates, CancellationToken cancellationToken)
    {
        var found = new HashSet<BoardCardId>();
        // why: a card in Done is finished whatever its issue says, so the tracker is asked only about the others
        foreach (var repo in candidates.Where(static c => !BoardDoneColumn.Is(c.Card.Column) && Key(c.Card) is not null).GroupBy(static c => c.Board.Repo, StringComparer.OrdinalIgnoreCase))
        {
            // why: the group holds only cards that have a key
            var closed = await issues.Closed([.. repo.Select(static c => new BoardIssueRef(Key(c.Card)!, c.Board.Repo)).Distinct()], cancellationToken).ConfigureAwait(false);
            if (closed.IsError)
            {
                return closed.Error;
            }

            // why: the same cards, so each still has its key
            found.UnionWith(repo.Where(c => closed.Value.Contains(Key(c.Card)!)).Select(static c => c.Card.Id));
        }

        return found;
    }

    private async ValueTask<Result<int>> Clear(List<Candidate> candidates, IReadOnlySet<BoardCardId> closed, IReadOnlySet<BoardCardId> rested, CancellationToken cancellationToken)
    {
        var cleared = 0;
        foreach (var candidate in candidates)
        {
            if (Next(candidate, closed, rested) is not { } next)
            {
                continue;
            }

            var held = await TakenOut(candidate, next.Archive, cancellationToken).ConfigureAwait(false);
            if (held.IsError || held.Value)
            {
                if (held.IsError)
                {
                    return held.Error;
                }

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

    // whether a card about to go to Done was taken out of it before; the history is read only for those
    private async ValueTask<Result<bool>> TakenOut(Candidate candidate, bool archive, CancellationToken cancellationToken)
    {
        if (archive)
        {
            return false;
        }

        var history = await views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, candidate.Card.Id.Value, cancellationToken).ConfigureAwait(false);
        return history.IsError ? history.Error : SentToDone.AndTakenOut(history.Value, candidate.Board.Columns);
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

    private sealed record Candidate(BoardCardRow Card, BoardRow Board);
}
