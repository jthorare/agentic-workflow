using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Puts on each card of a board its latest live workflow run from the workflow-runs view, plus its live launch tmux session and owner-waiting prompt when a skill session sits waiting for an answer.</summary>
internal static class CardRuns
{
    /// <summary>Joins the latest live workflow run (and any live launch session / owner-waiting question) onto each card whose id appears in a run's trigger payload.</summary>
    /// <param name="board">The composed board.</param>
    /// <param name="views">The views reader.</param>
    /// <param name="launchFiles">The launch marker files used to tell whether a live skill session is currently sitting at its prompt waiting on the owner.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The board with <see cref="BoardCardView.LatestRun"/> populated where a live run exists.</returns>
    internal static async ValueTask<Result<ComposedBoard>> Join(ComposedBoard board, IViewReader views, ILaunchFiles? launchFiles, CancellationToken cancellationToken)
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
        if (latestByCard.Count == 0)
        {
            return board;
        }

        var launchesByRun = await IndexLiveLaunches(latestByCard.Values, views, cancellationToken).ConfigureAwait(false);
        var cards = board.Cards.Select(c => latestByCard.TryGetValue(c.Card.Id.Value, out var run) ? AttachRun(c, run, launchesByRun, launchFiles) : c).ToList();
        var sessionOnly = FilterWorkflowGhosts(board.SessionOnly, latestByCard.Values, launchesByRun);
        return board with
        {
            Cards = cards,
            SessionOnly = sessionOnly,
        };
    }

    // Drop synthesized sessionOnly cards that belong to an active card-bound workflow run (e.g. a discovered agy process inside .claude/worktrees/wf-<slug>-<rev>-<occ>-*)
    // so the workflow's agent lives only on its real board card instead of showing a duplicate worktree-named ghost card.
    private static IReadOnlyList<BoardSessionOnlyCard>? FilterWorkflowGhosts(
        IReadOnlyList<BoardSessionOnlyCard>? sessionOnly,
        IEnumerable<WorkflowRunRow> cardRuns,
        Dictionary<string, LaunchRow> launchesByRun)
    {
        if (sessionOnly is null || sessionOnly.Count == 0)
        {
            return sessionOnly;
        }

        var worktreeTokens = cardRuns
            .Where(static r => IsActive(r.Status))
            .Select(static r => "wf-" + r.Id.Value.Replace('@', '-').Replace(':', '-'))
            .ToList();
        var claimedIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var launch in launchesByRun.Values)
        {
            _ = claimedIds.Add(LaunchSessionName.For(launch.Id));
            if (launch.SessionId is { } sid)
            {
                _ = claimedIds.Add(sid.Value);
            }

            if (launch.ReportedSessionId is { } rsid)
            {
                _ = claimedIds.Add(rsid.Value);
            }
        }

        var kept = sessionOnly.Where(s => !IsWorkflowGhost(s, worktreeTokens, claimedIds)).ToList();
        return kept.Count == 0 ? null : kept;
    }

    private static bool IsWorkflowGhost(BoardSessionOnlyCard card, List<string> worktreeTokens, HashSet<string> claimedIds) =>
        (card.Worktree is { Length: > 0 } wt && worktreeTokens.Exists(t => wt.Contains(t, StringComparison.OrdinalIgnoreCase)))
        || card.Sessions.Any(s => claimedIds.Contains(BoardLiveSessionMetadata.BareId(s)));

    private static async ValueTask<Dictionary<string, LaunchRow>> IndexLiveLaunches(IEnumerable<WorkflowRunRow> runs, IViewReader views, CancellationToken cancellationToken)
    {
        var activeRunIds = runs.Where(static r => IsActive(r.Status)).Select(static r => r.Id.Value).ToHashSet(StringComparer.Ordinal);
        if (activeRunIds.Count == 0)
        {
            return new Dictionary<string, LaunchRow>(StringComparer.Ordinal);
        }

        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (listed.IsError || listed.Value.Count == 0)
        {
            return new Dictionary<string, LaunchRow>(StringComparer.Ordinal);
        }

        var byRun = new Dictionary<string, LaunchRow>(StringComparer.Ordinal);
        foreach (var launch in listed.Value)
        {
            if (!launch.Live || launch.Step.Run is not { Length: > 0 } runId || !activeRunIds.Contains(runId))
            {
                continue;
            }

            if (!byRun.TryGetValue(runId, out var existing) || launch.Sequence > existing.Sequence)
            {
                byRun[runId] = launch;
            }
        }

        return byRun;
    }

    private static BoardCardView AttachRun(BoardCardView card, WorkflowRunRow run, Dictionary<string, LaunchRow> launchesByRun, ILaunchFiles? launchFiles)
    {
        if (!IsActive(run.Status) || !launchesByRun.TryGetValue(run.Id.Value, out var launch))
        {
            return card with { LatestRun = Summarize(run) };
        }

        var launchSession = $"{launch.Target.Value}/{LaunchSessionName.For(launch.Id)}";
        var waiting = launchFiles is not null && launchFiles.OwnerWaiting(launch.Id) && launchFiles.TurnEndedAt(launch.Id) is not null;
        var summary = Summarize(run) with
        {
            Status = waiting ? RunWords.Of(WorkflowRunStatus.Waiting) : run.Status,
            WaitingQuestion = waiting ? launch.OwnerWait?.Text : null,
            LaunchSession = launchSession,
        };
        return card with
        {
            LatestRun = summary,
            Sessions = PrependSession(card.Sessions, launchSession),
        };
    }

    private static IReadOnlyList<string> PrependSession(IReadOnlyList<string> existing, string session)
    {
        if (existing.Contains(session, StringComparer.Ordinal))
        {
            return existing;
        }

        return [session, .. existing];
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
