using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Composes a board at read time (D14 open-PR radar): the stored cards (views.db 0018) with the live state of the open PR each is bound to, and the open PRs no card on any board
/// is bound to as PR-only cards. An assigned-to-me board shows only its current assignments, with no PR-only or session-only cards. The PRs are Context's stored open PR records (<see cref="BoardPullReads"/>: <c language="text">IContextEngine.OpenPulls</c>, the records with
/// removed_at IS NULL AND blocked = 0, under the caller's audience); a PR's CI is the cached per-head review summary, and a head with none reads as "CI unknown". Nothing here
/// calls GitHub or writes a row, so a 'views rebuild' loses nothing: the radar is never stored.
/// </summary>
/// <param name="views">The boards, cards, worktrees and session links.</param>
/// <param name="pulls">The open PR records with the GitHub source's state, and the closed ones.</param>
/// <param name="summaries">The per-head review summaries (CI), read from the cache only.</param>
/// <param name="approvals">The profile: 'boards.prSync' and 'review.login'.</param>
/// <param name="clock">The read time the radar measures idle time against.</param>
/// <param name="sources">The live sessions and the Rex block each runs in: a fleet file's block is served only while its session runs in it.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class OpenPrBoardComposer(
    IBoardViewReader views, BoardPullReads pulls, IReviewSummaries summaries, IApprovedProfile approvals, TimeProvider clock, BoardLiveSources sources)
{
    internal OpenPrBoardComposer(IBoardViewReader views, IReviewFacts facts, IReviewSummaries summaries,
        IApprovedProfile approvals, TimeProvider clock, BoardLiveSources sources)
        : this(views, new BoardPullReads(facts, closed: null), summaries, approvals, clock, sources)
    {
    }

    /// <summary>The session collector's latest pass, which the composed sessions come from.</summary>
    internal SessionSnapshot? LatestScan() => sources.Sessions.Current;

    /// <summary>Composes the board.</summary>
    /// <param name="board">The board.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The board, null when no board has that id, or the error of a read.</returns>
    public ValueTask<Result<ComposedBoard?>> Compose(BoardId board, CancellationToken cancellationToken) => Stored(board, only: null, cancellationToken);

    /// <summary>Composes a board from its row: the one the views hold, or a default board recorded a moment ago that they don't hold yet.</summary>
    /// <param name="board">The board's row.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The board, or the error of a read.</returns>
    public async ValueTask<Result<ComposedBoard?>> Compose(BoardRow board, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(board);
        return await Compose(board, only: null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Composes one card of a board, so a card read does not pay for the whole board. No PR-only card comes with it.</summary>
    /// <param name="board">The card's board.</param>
    /// <param name="card">The card.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The board with that card alone (none when the board doesn't show it), null when no board has that id, or the error of a read.</returns>
    public ValueTask<Result<ComposedBoard?>> Compose(BoardId board, BoardCardId card, CancellationToken cancellationToken) => Stored(board, card, cancellationToken);

    // the board the views hold under that id: null when there is none or it is archived
    private async ValueTask<Result<ComposedBoard?>> Stored(BoardId board, BoardCardId? only, CancellationToken cancellationToken)
    {
        var row = await views.Get<BoardRow>(ViewNames.Boards, board.Value, cancellationToken).ConfigureAwait(false);
        if (row.IsError || row.Value is not { Archived: false })
        {
            return row.IsError ? row.Error : Results.Success<ComposedBoard?>(value: null);
        }

        return await Compose(row.Value, only, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<ComposedBoard?>> Compose(BoardRow board, BoardCardId? only, CancellationToken cancellationToken)
    {
        var local = await LocalWork.Read(views, cancellationToken).ConfigureAwait(false);
        if (local.IsError)
        {
            return local.Error;
        }

        var inputs = await Inputs(local.Value, cancellationToken).ConfigureAwait(false);
        return inputs.IsError ? inputs.Error : await Build((board, only), local.Value, inputs.Value, cancellationToken).ConfigureAwait(false);
    }

    // the profile's PR filter, configured repos and the open PR records, the two reads after the views
    private async ValueTask<Result<(ReviewFactsSnapshot Snapshot, BoardPrSyncSettings Sync, Mine Mine, IReadOnlyList<RepoEntry> Repos)>> Inputs(LocalWork local, CancellationToken cancellationToken)
    {
        var profile = await approvals.ForRead(cancellationToken).ConfigureAwait(false);
        if (profile.IsError)
        {
            return profile.Error;
        }

        var read = await pulls.Open(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var sync = profile.Value?.Profile.Boards?.PrSync ?? new BoardPrSyncSettings();
        var repos = profile.Value?.Profile.Repos ?? [];
        return (read.Value, sync, Mine.Of(sync, profile.Value?.Profile.Review?.Login, local), repos);
    }

    private async ValueTask<Result<ComposedBoard?>> Build(
        (BoardRow Board, BoardCardId? Only) asked, LocalWork local, (ReviewFactsSnapshot Snapshot, BoardPrSyncSettings Sync, Mine Mine, IReadOnlyList<RepoEntry> Repos) inputs, CancellationToken cancellationToken)
    {
        var (board, only) = asked;
        var now = clock.GetUtcNow();
        var open = OpenPulls(board, inputs.Snapshot);
        var stored = local.Cards.Where(c => ActiveOn(c, board.Id)).ToList();
        // why: a card read asks for one card, so an assigned board composes it even when its assignment no longer shows it
        var boardCards = stored.Where(c => board.Shows(c.Id) || (c.Id == only && !c.Removed)).ToList();
        var unbound = Unbound(board, open, local, inputs.Mine);
        var launched = await CardLaunches.Read(views, boardCards, (sources.Sessions.Current, sources.Files), now, cancellationToken).ConfigureAwait(false);
        if (launched.IsError)
        {
            return launched.Error;
        }

        var clones = BoardRepoClones.Of(board.Repo, inputs.Repos, sources.Origins);
        var asks = new BoardLiveSessionInputs(board, boardCards, unbound, local, inputs.Repos, clones) { Launched = launched.Value.Claimed };
        var live = BoardLiveSessions.Resolve(asks, sources.Sessions.Current, sources.Fleet, cancellationToken);
        var statuses = new Dictionary<string, BoardPrStatus>(StringComparer.Ordinal);
        var running = BoardWorkingSessions.Running(sources.Sessions.Current, now)
            .Union(launched.Value.Working, StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);

        var alive = Alive(sources.Sessions.Current, launched.Value.Claimed);
        var bound = Bound(boardCards, only, open);
        var (cards, handsOff) = await Cards(bound, local, (inputs.Sync, now, live, launched.Value, running, alive), statuses, cancellationToken).ConfigureAwait(false);
        var prOnly = await PrOnly(only is null ? unbound : [], local, (inputs.Sync, now, live, launched.Value, running, alive), statuses, cancellationToken).ConfigureAwait(false);
        var leftBehind = statuses.Values.Count(s => s.Radar is not null && !handsOff.Contains(s.Pr));
        var known = await WithClosedPulls(cards, cancellationToken).ConfigureAwait(false);
        var ended = await WithEndedAgents(known, (boardCards, launched.Value), cancellationToken).ConfigureAwait(false);
        if (ended.IsError)
        {
            return ended.Error;
        }

        var composed = new ComposedBoard(board, ended.Value, prOnly, leftBehind, inputs.Snapshot.Github) { SessionOnly = board.Assignee is null && live.SessionOnly.Count > 0 ? live.SessionOnly : null };
        return WithPulls(WithTheRest(composed, local, stored), inputs.Snapshot) with { PullsSkipped = await PullsSkipped(inputs.Repos.FirstOrDefault(r => clones?.Contains(r.Name) is true), cancellationToken).ConfigureAwait(false) };
    }

    // why the first checkout of the repo: the sweep reads through that one. The origin was just asked for the clones, so this starts no git of its own, and it calls no forge
    private async ValueTask<string?> PullsSkipped(RepoEntry? checkout, CancellationToken cancellationToken)
    {
        if (checkout is null || sources is not { Origins: { } origins, Forge: { } forges })
        {
            return null;
        }

        var current = await forges.Current(cancellationToken).ConfigureAwait(false);
        if (current.IsError || current.Value is not { } forge || ForgeSkips.Of(forge, checkout.Path, origins) is not { } origin)
        {
            return null;
        }

        return ForgeSkips.Line(forge, checkout.Name, origin.Host);
    }

    // the open PRs no card is bound to, none on an assigned-to-me board. A one-card read composes none of them, but their sessions are still theirs, not the card's
    private static List<KeyValuePair<string, ReviewPull>> Unbound(BoardRow board, Dictionary<string, ReviewPull> open, LocalWork local, Mine mine) =>
        board.Assignee is null ? [.. open.Where(o => !local.BoundByCard.Contains(o.Key) && mine.Shows(o.Value, o.Key))] : [];

    // the cards to compose, each with its open PR if it has one
    private static List<(BoardCardRow Card, ReviewPull? Pull)> Bound(List<BoardCardRow> shown, BoardCardId? only, Dictionary<string, ReviewPull> open) =>
        [.. shown.Where(c => only is null || c.Id == only).Select(c => (c, c.PrimaryPr is { } pr && open.TryGetValue(Key(pr), out var pull) ? pull : null))];

    // the cards taken off the board and the ones its assignment no longer shows
    private static ComposedBoard WithTheRest(ComposedBoard composed, LocalWork local, List<BoardCardRow> stored)
    {
        var saved = stored.Where(c => !composed.Board.Shows(c.Id)).ToList();
        return WithOffBoard(composed with { Saved = saved.Count > 0 ? saved : null }, local);
    }

    // the offer to read the pull requests of the board's repo
    private static ComposedBoard WithPulls(ComposedBoard composed, ReviewFactsSnapshot snapshot) =>
        composed with { ReadPulls = snapshot.Unread.Contains(composed.Board.Repo ?? string.Empty, StringComparer.OrdinalIgnoreCase) ? composed.Board.Repo : null };

    private static Dictionary<string, ReviewPull> OpenPulls(BoardRow board, ReviewFactsSnapshot snapshot) =>
        snapshot.Pulls
            .Where(p => board.Repo is null || string.Equals(p.Repo, board.Repo, StringComparison.OrdinalIgnoreCase))
            .GroupBy(static p => BoardPr.Format(p.Repo, p.Number), StringComparer.Ordinal)
            .ToDictionary(static g => g.Key, static g => g.First(), StringComparer.Ordinal);

    // why: a card a person removed is on its own list; the other cards off the board are the ones cleanup archived (issue 5999). An assigned-to-me board draws members only, so a restore brings back nothing else
    private static ComposedBoard WithOffBoard(ComposedBoard composed, LocalWork local)
    {
        var off = local.Cards.Where(c => c.Board == composed.Board.Id && (c.Archived || c.Removed)).ToList();
        var removed = NewestFirst(off.Where(static c => c.Removed));
        var finished = NewestFirst(off.Where(c => !c.Removed && composed.Board.Shows(c.Id)));
        return composed with { Removed = removed.Count > 0 ? removed : null, Finished = finished.Count > 0 ? finished : null, FinishedCount = finished.Count };
    }

    private static List<BoardCardRow> NewestFirst(IEnumerable<BoardCardRow> cards) =>
        [.. cards.OrderByDescending(static c => c.UpdatedAt).ThenBy(static c => c.Id.Value, StringComparer.Ordinal)];

    // the board's own cards, each with its open PR's state; also the PRs a hands-off card holds, which don't count as left behind
    private async ValueTask<(List<BoardCardView> Cards, HashSet<string> HandsOff)> Cards(
        List<(BoardCardRow Card, ReviewPull? Pull)> bound, LocalWork local, (BoardPrSyncSettings Sync, DateTimeOffset Now, BoardLiveSessions Live, CardLaunches Launched, IReadOnlySet<string> Running, IReadOnlySet<string> Alive) at, Dictionary<string, BoardPrStatus> statuses, CancellationToken cancellationToken)
    {
        var cards = new List<BoardCardView>(bound.Count);
        var handsOff = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (card, pull) in bound)
        {
            var pr = pull is null ? null : await Status(pull, at.Sync, at.Now, cancellationToken).ConfigureAwait(false);
            if (pr is not null)
            {
                statuses[pr.Pr] = pr;
                _ = card.HandsOff && handsOff.Add(pr.Pr);
            }

            var sessions = RunningFirst(at.Launched.Add(card.Id, at.Live.SessionsFor(card.Id, local.SessionsOf(card.Id, card.PrimaryPr, card.IssueKey))), at.Alive);
            cards.Add(new BoardCardView(card, pr, local.WorktreesOf(card.Id, card.PrimaryPr), sessions) { RexBlocks = at.Live.BlocksOf(sessions), WorkingSessions = BoardWorkingSessions.Count(sessions, at.Running), OfIssue = BoardCardStanding.OfIssue(card) });
        }

        return (cards, handsOff);
    }

    // why: a bound PR that isn't open merged, was closed or has no record, and only the stored records tell which (issue 6340)
    private async ValueTask<List<BoardCardView>> WithClosedPulls(List<BoardCardView> cards, CancellationToken cancellationToken)
    {
        var gone = cards.Where(static c => c.Pr is null).Select(static c => c.Card.PrimaryPr).OfType<string>().Select(Key).Distinct(StringComparer.Ordinal).ToList();
        var closed = await pulls.Closed(gone, cancellationToken).ConfigureAwait(false);
        return closed.Count == 0
            ? cards
            : [.. cards.Select(c => c is { Pr: null, Card.PrimaryPr: { } pr } && closed.TryGetValue(Key(pr), out var pull) ? c with { PrMerged = pull.Merged } : c)];
    }

    private async ValueTask<Result<List<BoardCardView>>> WithEndedAgents(
        List<BoardCardView> cards, (List<BoardCardRow> Rows, CardLaunches Launched) read, CancellationToken cancellationToken)
    {
        cards = [.. cards.Select(c => read.Launched.StartFailedAt(c.Card.Id) is { } failed ? c with { StartFailedAt = failed } : c)];
        if (sources.Ended is not { } agents)
        {
            return cards;
        }

        var ended = await agents.Of(views, read.Rows, read.Launched, cancellationToken).ConfigureAwait(false);
        return ended.IsError ? ended.Error : cards.Select(c => ended.Value.TryGetValue(c.Card.Id, out var refusal) ? c with { AgentEnded = true, ResumeRefusal = refusal } : c).ToList();
    }

    // open PRs no card is bound to, newest first: a draft parks in Drafts, the rest wait In Review
    private async ValueTask<List<BoardPrOnlyCard>> PrOnly(
        IEnumerable<KeyValuePair<string, ReviewPull>> unbound, LocalWork local, (BoardPrSyncSettings Sync, DateTimeOffset Now, BoardLiveSessions Live, CardLaunches Launched, IReadOnlySet<string> Running, IReadOnlySet<string> Alive) at, Dictionary<string, BoardPrStatus> statuses, CancellationToken cancellationToken)
    {
        var prOnly = new List<BoardPrOnlyCard>();
        foreach (var (key, pull) in unbound.OrderByDescending(static o => o.Value.UpdatedAt))
        {
            var status = await Status(pull, at.Sync, at.Now, cancellationToken).ConfigureAwait(false);
            statuses[key] = status;
            var sessions = RunningFirst(local.SessionsOf(card: null, key), at.Alive);
            prOnly.Add(new BoardPrOnlyCard(status, pull.Draft ? DefaultBoard.Drafts : DefaultBoard.InReview,
                local.WorktreesOf(card: null, key), sessions)
            {
                RexBlocks = at.Live.BlocksOf(sessions),
                WorkingSessions = BoardWorkingSessions.Count(sessions, at.Running),
            });
        }

        return prOnly;
    }

    private static HashSet<string> Alive(SessionSnapshot? scan, IReadOnlySet<string> launched) => [.. scan?.Sessions.Select(static s => s.Ref.Id.Value) ?? [], .. launched];

    // why: Open in Rex, Peek and the rail take the first session, and the links come by id, ended ones too
    private static IReadOnlyList<string> RunningFirst(IReadOnlyList<string> sessions, IReadOnlySet<string> alive) =>
        [.. sessions.OrderByDescending(s => alive.Contains(BoardLiveSessionMetadata.BareId(s)))];

    private static bool ActiveOn(BoardCardRow card, BoardId board) => card.Board == board && !card.Archived;

    private static string Key(string pr) => BoardPr.TryParse(pr, out var repo, out var number) ? BoardPr.Format(repo, number) : pr;

    private async ValueTask<BoardPrStatus> Status(ReviewPull pull, BoardPrSyncSettings sync, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var summary = await Summary(pull, cancellationToken).ConfigureAwait(false);
        var ci = summary?.Ci;
        var conflict = pull.Mergeable is { } mergeable ? !mergeable : (bool?)null;
        return new BoardPrStatus(BoardPr.Format(pull.Repo, pull.Number), pull.Title, pull.Author, pull.Url, pull.Draft, BoardRadarRules.Review(pull), ci, conflict, pull.UpdatedAt,
            BoardRadarRules.Bucket(pull, ci, sync.Stale, now), summary?.NotRun);
    }

    // why: the cache only; a missing head, a bad name or no summary on that head all read as "CI unknown", never as a failure of the board
    private async ValueTask<ReviewSummary?> Summary(ReviewPull pull, CancellationToken cancellationToken)
    {
        if (pull.HeadSha is not { } sha || !ReviewPullRef.IsSha(sha) || ReviewPullRef.TryParse(pull.Repo, pull.Number) is not { } reference)
        {
            return null;
        }

        var summary = await summaries.Read(reference, sha, cancellationToken).ConfigureAwait(false);
        return summary.IsError ? null : summary.Value;
    }
}
