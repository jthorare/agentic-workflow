using System.Collections.Frozen;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Puts on each card of a board its latest live workflow run from the workflow-runs view, plus its live launch tmux session and owner-waiting prompt when a skill session sits waiting for an answer.</summary>
internal static partial class CardRuns
{
    private static readonly TimeSpan _lockWaitFresh = TimeSpan.FromSeconds(30);

    /// <summary>Joins the latest live workflow run (and any live launch session / owner-waiting question / step progress / heartbeat) onto each card whose id appears in a run's trigger payload.</summary>
    /// <param name="board">The composed board.</param>
    /// <param name="views">The views reader.</param>
    /// <param name="launchFiles">The launch marker files used to tell whether a live skill session is currently sitting at its prompt waiting on the owner.</param>
    /// <param name="sources">The run progress reader and the session scan.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The board with <see cref="BoardCardView.LatestRun"/> populated where a live run exists.</returns>
    internal static async ValueTask<Result<ComposedBoard>> Join(
        ComposedBoard board,
        IBoardViewReader views,
        ILaunchSignals? launchFiles,
        CardRunSources sources,
        CancellationToken cancellationToken)
    {
        var progress = sources.Progress;
        if (board.Cards.Count == 0)
        {
            return board;
        }

        var latest = await Latest(board.Cards, progress, views, cancellationToken).ConfigureAwait(false);
        if (latest.IsError)
        {
            return latest.Error;
        }

        var (runs, latestByCard) = latest.Value;
        if (latestByCard.Count == 0)
        {
            return board;
        }

        var launchesByRun = await IndexLiveLaunches(latestByCard.Values, views, cancellationToken).ConfigureAwait(false);
        var lookup = progress is null ? CardRunStepLookup.Empty : await progress.Load(latestByCard.Values, cancellationToken).ConfigureAwait(false);
        var withAgent = await ReadWithAgent(progress, views, cancellationToken).ConfigureAwait(false);
        var env = new AttachContext(launchesByRun, lookup, launchFiles, progress?.Liveness, progress?.Now, runs, withAgent) { Scan = sources.Scan, Seats = progress?.Seats };
        var cards = board.Cards.Select(c => latestByCard.TryGetValue(c.Card.Id.Value, out var run) ? AttachRun(c, run, env) : c).ToList();
        var placed = await CardRunPlaces.Mark(cards, views, cancellationToken).ConfigureAwait(false);
        if (placed.IsError)
        {
            return placed.Error;
        }

        return board with { Cards = placed.Value, SessionOnly = FilterWorkflowGhosts(board.SessionOnly, latestByCard.Values, launchesByRun) };
    }

    private static ValueTask<Result<CardRunLookup>> ReadRuns(CardRunProgressReader? progress, IBoardViewReader views, CancellationToken cancellationToken) =>
        progress?.Runs is { } kept ? kept.Read(views, cancellationToken) : CardRunIndex.Fresh(views, cancellationToken);

    // why: launches that can't be read leave the agent not known, and never fail the board
    private static async ValueTask<FrozenSet<string>> ReadWithAgent(CardRunProgressReader? progress,
        IBoardViewReader views, CancellationToken cancellationToken)
    {
        var read = progress?.Runs is { } kept
            ? await kept.WithAgent(views, cancellationToken).ConfigureAwait(false)
            : await CardRunIndex.FreshWithAgent(views, cancellationToken).ConfigureAwait(false);
        return read.IsError ? [] : read.Value;
    }

    private sealed record AttachContext(
        Dictionary<string, LaunchRow> LaunchesByRun,
        CardRunStepLookup Lookup,
        ILaunchSignals? LaunchFiles,
        LaunchLiveness? Liveness,
        DateTimeOffset? Now,
        CardRunLookup Runs,
        FrozenSet<string> WithAgent)
    {
        public CardStepSeats? Seats { get; init; }

        public SessionSnapshot? Scan { get; init; }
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
            .Where(static r => RunWords.IsActive(r.Status))
            .Select(static r => CardRunWorktrees.FolderOf(r.Id))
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

    private static async ValueTask<Dictionary<string, LaunchRow>> IndexLiveLaunches(IEnumerable<WorkflowRunRow> runs,
        IBoardViewReader views, CancellationToken cancellationToken)
    {
        var activeRunIds = runs.Where(static r => RunWords.IsActive(r.Status)).Select(static r => r.Id.Value).ToHashSet(StringComparer.Ordinal);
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

    private static BoardCardView AttachRun(BoardCardView card, WorkflowRunRow run, AttachContext env)
    {
        var active = RunWords.IsActive(run.Status);
        var launch = active && env.LaunchesByRun.TryGetValue(run.Id.Value, out var live) ? live : null;
        var sessionWaits = IsOwnerWaiting(launch, env.LaunchFiles);
        var launchSession = launch is null ? null : $"{launch.Target.Value}/{LaunchSessionName.For(launch.Id)}";
        var baseSummary = WithWait(Summarize(run), env.Lookup.QuestionFor(run), sessionWaits, launch, env) with { LaunchSession = launchSession };
        var input = new CardRunProgressInput(run, env.Lookup.SpecFor(run), env.Lookup.NodesFor(run), launch, env.LaunchFiles, env.Liveness, active, sessionWaits);
        var summary = CardRunProgress.Enrich(baseSummary, input) with { Outcome = RunOutcomes.Of(env.Lookup.SpecFor(run), env.Lookup.NodesFor(run)) };
        return card with
        {
            LatestRun = summary,
            Sessions = launch is null || launchSession is null ? card.Sessions : AgentFirst(card.Sessions, launchSession, launch, env.Scan),
            HadAgent = env.Runs.Of(card.Card.Id.Value).Any(r => env.WithAgent.Contains(r.Id.Value)),
        };
    }

    // why: a run waits when its ledger holds an open question (ask_owner or an agent's) or its session sits at its prompt; only the first leaves no launch mark (issue 5865)
    private static BoardCardRunSummary WithWait(BoardCardRunSummary summary, string? question, bool sessionWaits, LaunchRow? launch, AttachContext env)
    {
        if (question is null && !sessionWaits)
        {
            return summary with { LockWait = LockWaitOf(launch, env), SeatWait = RunWords.IsActive(summary.Status) ? env.Seats?.WaitOf(summary.RunId) : null };
        }

        return summary with
        {
            AsksOwner = true,
            Status = RunWords.Of(WorkflowRunStatus.Waiting),
            WaitingQuestion = question ?? launch?.OwnerWait?.Text,
        };
    }

    private static bool IsOwnerWaiting(LaunchRow? launch, ILaunchSignals? files) =>
        launch is not null && files is not null && files.OwnerWaiting(launch.Id) && files.TurnEndedAt(launch.Id) is not null
        && launch.OwnerWait?.PromptedPast(files.OwnerPromptedAt(launch.Id)) != true;

    // why: the waiter rewrites its file every 5 s, so an old one is a waiter that was killed
    private static BoardCardLockWait? LockWaitOf(LaunchRow? launch, AttachContext env) =>
        launch is not null && env.Now is { } now && env.LaunchFiles?.LockWait(launch.Id) is { } wait && now - wait.Beat <= _lockWaitFresh
            ? new BoardCardLockWait(wait.Lock, wait.Since)
            : null;

    // why: the card's link may list the run's agent already, under any of its names. It stays one entry, and first: the desktop opens the first one
    private static IReadOnlyList<string> AgentFirst(IReadOnlyList<string> listed, string launchSession, LaunchRow launch, SessionSnapshot? scan)
    {
        var names = CardLaunches.NamesOf(launch, scan?.Sessions.FirstOrDefault(s => s.LaunchId == launch.Id));
        bool Mine(string session) => names.Contains(BoardLiveSessionMetadata.BareId(session), StringComparer.Ordinal);
        return [listed.FirstOrDefault(Mine) ?? launchSession, .. listed.Where(s => !Mine(s))];
    }

    private static Dictionary<string, WorkflowRunRow> IndexLatest(IReadOnlyList<BoardCardView> cards, CardRunLookup runs)
    {
        var latestByCard = new Dictionary<string, WorkflowRunRow>(StringComparer.Ordinal);
        foreach (var card in cards.Select(static c => c.Card.Id.Value))
        {
            foreach (var run in runs.Shown(card))
            {
                if (!latestByCard.TryGetValue(card, out var existing) || IsNewer(run, existing))
                {
                    latestByCard[card] = run;
                }
            }
        }

        return latestByCard;
    }

    private static bool IsNewer(WorkflowRunRow candidate, WorkflowRunRow existing)
    {
        var candidateActive = RunWords.IsActive(candidate.Status);
        var existingActive = RunWords.IsActive(existing.Status);
        if (candidateActive != existingActive)
        {
            return candidateActive;
        }

        return candidate.StartedAt != existing.StartedAt
            ? candidate.StartedAt > existing.StartedAt
            : candidate.Sequence > existing.Sequence;
    }

    private static BoardCardRunSummary Summarize(WorkflowRunRow run) =>
        new(run.Id, WorkflowSlugOf(run.Id.Value), run.Status, run.Error, run.StartedAt, run.EndedAt);

    private static string WorkflowSlugOf(string runId)
    {
        var at = runId.IndexOf('@', StringComparison.Ordinal);
        return at > 0 ? runId[..at] : runId;
    }
}
