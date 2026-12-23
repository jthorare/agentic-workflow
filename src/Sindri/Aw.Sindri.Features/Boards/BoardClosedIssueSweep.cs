using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Clears finished cards off the boards, as part of the 'board-pr-sweep' tick. A card whose tracker issue (GitHub or Linear) is closed moves to the board's Done column, and a card
/// that stood in Done for <see cref="Visible"/> without a change is archived there, whoever moved it. Archiving deletes nothing and stops nothing: the card stays in the ledger,
/// 'sindri board card reopen' brings it back, and a Linear sync leaves it archived. Each write runs under <see cref="ICardAutomationGate.Automated"/>. A hands-off card and a card
/// with an active workflow run are left untouched; a card with an open PR, or with an agent that runs or asks, is not archived.
/// </summary>
/// <param name="views">The boards, the cards, their session links and the workflow runs.</param>
/// <param name="issues">Which tracker issues are closed.</param>
/// <param name="cards">Moves and archives the cards.</param>
/// <param name="gate">The per-card lock.</param>
/// <param name="pulls">The open PRs.</param>
/// <param name="sessions">The agent sessions of the collector's latest pass.</param>
/// <param name="clock">Says how long a card stood in Done.</param>
internal sealed class BoardClosedIssueSweep(
    IViewReader views, IClosedIssueIndex issues, IBoardCards cards, ICardAutomationGate gate, IOpenPrHeads pulls, ISessionSnapshot sessions, TimeProvider clock)
{
    /// <summary>How long a finished card stays in Done after its last change: a day, so what finished overnight is still there in the morning.</summary>
    internal static readonly TimeSpan Visible = TimeSpan.FromHours(24);

    public async ValueTask<Result<int>> Run(CancellationToken cancellationToken)
    {
        var local = await LocalWork.Read(views, cancellationToken).ConfigureAwait(false);
        if (local.IsError)
        {
            return local.Error;
        }

        var candidates = await Candidates(local.Value.Cards, cancellationToken).ConfigureAwait(false);
        if (candidates.IsError || candidates.Value.Count == 0)
        {
            return candidates.IsError ? candidates.Error : 0;
        }

        var closed = await ClosedKeys(candidates.Value, cancellationToken).ConfigureAwait(false);
        if (closed.IsError)
        {
            return closed.Error;
        }

        var open = await OpenPrs(cancellationToken).ConfigureAwait(false);
        return open.IsError
            ? open.Error
            : await Clear(candidates.Value, new Facts(local.Value, closed.Value, open.Value, sessions.Current, clock.GetUtcNow()), cancellationToken).ConfigureAwait(false);
    }

    private static string? Key(BoardCardRow card) => string.IsNullOrWhiteSpace(card.IssueKey) ? null : card.IssueKey.Trim();

    // where a card goes now and whether it is archived there; null when it stays as it is
    private static (string Column, bool Archive)? Next(Candidate candidate, Facts facts)
    {
        var (card, board) = candidate;
        var done = BoardDoneColumn.Of(board.Columns);
        var closed = Key(card) is { } key && facts.Closed.Contains(key);
        // why: a board's last column may have any name, so there only a closed issue says the card is finished
        var finished = BoardDoneColumn.Is(card.Column) || (closed && string.Equals(card.Column, done, StringComparison.OrdinalIgnoreCase));
        if (!finished)
        {
            return closed && done is not null ? (done, false) : null;
        }

        return (BoardCardRules.Column(board.Columns, card.Column) ?? done) is { } column && IsAtRest(card, facts) ? (column, true) : null;
    }

    private static bool IsAtRest(BoardCardRow card, Facts facts) =>
        facts.Now - card.UpdatedAt >= Visible
        // why: without its card an open PR comes back as a PR-only card; when nobody can say what is open, the card waits
        && (card.PrimaryPr is not { } pr || facts.Open?.Contains(BoardSessionScope.NormalPr(pr)) == false)
        && !BoardWorkingSessions.AtWork(card, facts.Local, facts.Sessions, facts.Now);

    private async ValueTask<Result<List<Candidate>>> Candidates(IReadOnlyList<BoardCardRow> all, CancellationToken cancellationToken)
    {
        var allBoards = await views.List<BoardRow>(ViewNames.Boards, cancellationToken).ConfigureAwait(false);
        if (allBoards.IsError)
        {
            return allBoards.Error;
        }

        var active = await ActiveRunCards(cancellationToken).ConfigureAwait(false);
        if (active.IsError)
        {
            return active.Error;
        }

        var boards = allBoards.Value.Where(static b => !b.Archived && b.Assignee is null).ToDictionary(static b => b.Id);
        return all
            .Where(c => !c.Archived && !c.HandsOff && boards.ContainsKey(c.Board) && !active.Value.Contains(c.Id.Value))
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

    // null when the GitHub source can't be trusted to say what is open
    private async ValueTask<Result<IReadOnlySet<string>?>> OpenPrs(CancellationToken cancellationToken)
    {
        var heads = await pulls.Open(cancellationToken).ConfigureAwait(false);
        return heads.IsError
            ? heads.Error
            : Results.Success<IReadOnlySet<string>?>(heads.Value?.Select(static h => BoardPr.Format(h.Repo, h.Number)).ToHashSet(StringComparer.Ordinal));
    }

    private async ValueTask<Result<int>> Clear(List<Candidate> candidates, Facts facts, CancellationToken cancellationToken)
    {
        var cleared = 0;
        foreach (var candidate in candidates)
        {
            if (Next(candidate, facts) is not { } next)
            {
                continue;
            }

            var card = candidate.Card;
            var moved = await gate.Automated(
                card.Id,
                (fresh, ct) => fresh.Archived || fresh.Version != card.Version   // why: it changed since the read, so the next tick decides again
                    ? ValueTask.FromResult(Results.Success(new BoardCardWritten(fresh, Sequence: null, Changed: false)))
                    : cards.Move(new BoardCardMoving(card.Id, next.Column, Version: null, Automated: true) { Archive = next.Archive }, ct),
                cancellationToken).ConfigureAwait(false);
            if (moved.IsError)
            {
                if (string.Equals(moved.Error.Code, SindriErrors.CardHandsOff.Code, StringComparison.Ordinal))
                {
                    continue;
                }

                return moved.Error;
            }

            cleared += moved.Value.Changed ? 1 : 0;
        }

        return cleared;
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

    private sealed record Candidate(BoardCardRow Card, BoardRow Board);

    private sealed record Facts(LocalWork Local, IReadOnlySet<string> Closed, IReadOnlySet<string>? Open, SessionSnapshot? Sessions, DateTimeOffset Now);
}
