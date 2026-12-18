using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Composes a board at read time (D14 open-PR radar): the stored cards (views.db 0018) with the live state of the open PR each is bound to, and the open PRs no card on any board
/// is bound to as PR-only cards. The PRs are Context's stored open PR records (<see cref="IReviewFacts"/>: <c language="text">IContextEngine.OpenPulls</c>, the records with
/// removed_at IS NULL AND blocked = 0, under the caller's audience); a PR's CI is the cached per-head review summary, and a head with none reads as "CI unknown". Nothing here
/// calls GitHub or writes a row, so a 'views rebuild' loses nothing: the radar is never stored.
/// </summary>
/// <param name="views">The boards, cards, worktrees and session links.</param>
/// <param name="facts">The open PR records and the GitHub source's state.</param>
/// <param name="summaries">The per-head review summaries (CI), read from the cache only.</param>
/// <param name="approvals">The profile: 'boards.prSync' and 'review.login'.</param>
/// <param name="clock">The read time the radar measures idle time against.</param>
/// <param name="fleet">The aw:fleet state files: the Rex block each session runs in.</param>
/// <param name="collector">The session collector's latest pass: a fleet file's block is served only while its session runs in it.</param>
internal sealed class OpenPrBoardComposer(
    IViewReader views, IReviewFacts facts, IReviewSummaries summaries, IApprovedProfile approvals, TimeProvider clock, IFleetStates fleet, ISessionSnapshot collector)
{
    /// <summary>Composes the board.</summary>
    /// <param name="board">The board.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The board, null when no board has that id, or the error of a read.</returns>
    public async ValueTask<Result<ComposedBoard?>> Compose(BoardId board, CancellationToken cancellationToken)
    {
        var row = await views.Get<BoardRow>(ViewNames.Boards, board.Value, cancellationToken).ConfigureAwait(false);
        if (row.IsError || row.Value is null)
        {
            return row.IsError ? row.Error : Results.Success<ComposedBoard?>(value: null);
        }

        return await Compose(row.Value, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Composes a board from its row: the one the views hold, or a default board recorded a moment ago that they don't hold yet.</summary>
    /// <param name="board">The board's row.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The board, or the error of a read.</returns>
    public async ValueTask<Result<ComposedBoard?>> Compose(BoardRow board, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(board);
        var local = await LocalWork.Read(views, cancellationToken).ConfigureAwait(false);
        if (local.IsError)
        {
            return local.Error;
        }

        var inputs = await Inputs(local.Value, cancellationToken).ConfigureAwait(false);
        return inputs.IsError ? inputs.Error : await Build(board, local.Value, inputs.Value, cancellationToken).ConfigureAwait(false);
    }

    // why: the Rex block of a session lives only in its aw:fleet state file (REX_BLOCK, checked by the reader), and a killed or rebooted session never writes Ended there, so
    // liveness is the collector's: a block is served only for a session its latest pass sees running. Only the live sessions linked to THIS board are read (O(K), never scanning dead files).
    private Dictionary<string, string> RexBlocks(HashSet<string> neededSessions, CancellationToken cancellationToken)
    {
        var blocks = new Dictionary<string, string>(StringComparer.Ordinal);
        if (neededSessions.Count == 0 || collector.Current is not { } snapshot)
        {
            return blocks;
        }

        var live = snapshot.Sessions.Where(s => neededSessions.Contains(s.Ref.Id.Value)).Select(static s => s.Ref).Distinct().ToList();
        if (live.Count == 0)
        {
            return blocks;
        }

        var read = fleet.Read(live, cancellationToken);
        if (read.IsError)
        {
            return blocks;
        }

        var liveSet = live.ToHashSet();
        foreach (var file in read.Value.Where(f => f.State != HookState.Ended && liveSet.Contains(new SessionRef(f.Provider, f.Session))))
        {
            if (file.Env.TryGetValue("REX_BLOCK", out var block) && !string.IsNullOrWhiteSpace(block))
            {
                blocks[file.Session.Value] = block;
            }
        }

        return blocks;
    }

    private static HashSet<string> NeededSessions(List<BoardCardRow> cards, List<KeyValuePair<string, ReviewPull>> unbound, LocalWork local) =>
        [.. cards.SelectMany(c => local.SessionsOf(c.Id, c.PrimaryPr)).Concat(unbound.SelectMany(u => local.SessionsOf(card: null, u.Key)))];

    private static IReadOnlyList<string> BlocksOf(IReadOnlyList<string> sessions, Dictionary<string, string> blocks) =>
        [.. sessions.Select(s => blocks.GetValueOrDefault(s)).OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    // the profile's PR filter and the open PR records, the two reads after the views
    private async ValueTask<Result<(ReviewFactsSnapshot Snapshot, BoardPrSyncSettings Sync, Mine Mine)>> Inputs(LocalWork local, CancellationToken cancellationToken)
    {
        var profile = await approvals.ForRead(cancellationToken).ConfigureAwait(false);
        if (profile.IsError)
        {
            return profile.Error;
        }

        var read = await facts.Read(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var sync = profile.Value?.Profile.Boards?.PrSync ?? new BoardPrSyncSettings();
        return (read.Value, sync, Mine.Of(sync, profile.Value?.Profile.Review?.Login, local));
    }

    private async ValueTask<Result<ComposedBoard?>> Build(
        BoardRow board, LocalWork local, (ReviewFactsSnapshot Snapshot, BoardPrSyncSettings Sync, Mine Mine) inputs, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var open = inputs.Snapshot.Pulls
            .Where(p => board.Repo is null || string.Equals(p.Repo, board.Repo, StringComparison.OrdinalIgnoreCase))
            .GroupBy(static p => BoardPr.Format(p.Repo, p.Number), StringComparer.Ordinal)
            .ToDictionary(static g => g.Key, static g => g.First(), StringComparer.Ordinal);
        var boardCards = local.Cards.Where(c => c.Board == board.Id).ToList();
        var unbound = open.Where(o => !local.BoundByCard.Contains(o.Key) && inputs.Mine.Shows(o.Value, o.Key)).ToList();
        var rex = RexBlocks(NeededSessions(boardCards, unbound, local), cancellationToken);
        var statuses = new Dictionary<string, BoardPrStatus>(StringComparer.Ordinal);

        var cards = new List<BoardCardView>(boardCards.Count);
        var handsOff = new HashSet<string>(StringComparer.Ordinal);
        foreach (var card in boardCards)
        {
            var pr = card.PrimaryPr is { } bound && open.TryGetValue(Key(bound), out var pull) ? await Status(pull, inputs.Sync, now, cancellationToken).ConfigureAwait(false) : null;
            if (pr is not null)
            {
                statuses[pr.Pr] = pr;
                _ = card.HandsOff && handsOff.Add(pr.Pr);
            }

            var sessions = local.SessionsOf(card.Id, card.PrimaryPr);
            cards.Add(new BoardCardView(card, pr, local.WorktreesOf(card.Id, card.PrimaryPr), sessions) { RexBlocks = BlocksOf(sessions, rex) });
        }

        var prOnly = await PrOnly(unbound, local, (inputs.Sync, now, rex), statuses, cancellationToken).ConfigureAwait(false);
        var leftBehind = statuses.Values.Count(s => s.Radar is not null && !handsOff.Contains(s.Pr));
        return new ComposedBoard(board, cards, prOnly, leftBehind, inputs.Snapshot.Github);
    }

    // open PRs no card is bound to, newest first: a draft parks in Drafts, the rest wait In Review
    private async ValueTask<List<BoardPrOnlyCard>> PrOnly(
        IEnumerable<KeyValuePair<string, ReviewPull>> unbound, LocalWork local, (BoardPrSyncSettings Sync, DateTimeOffset Now, Dictionary<string, string> Rex) at, Dictionary<string, BoardPrStatus> statuses, CancellationToken cancellationToken)
    {
        var prOnly = new List<BoardPrOnlyCard>();
        foreach (var (key, pull) in unbound.OrderByDescending(static o => o.Value.UpdatedAt))
        {
            var status = await Status(pull, at.Sync, at.Now, cancellationToken).ConfigureAwait(false);
            statuses[key] = status;
            var sessions = local.SessionsOf(card: null, key);
            prOnly.Add(new BoardPrOnlyCard(status, pull.Draft ? BoardPrOnlyCard.Drafts : BoardPrOnlyCard.InReview, local.WorktreesOf(card: null, key), sessions) { RexBlocks = BlocksOf(sessions, at.Rex) });
        }

        return prOnly;
    }

    private static string Key(string pr) => BoardPr.TryParse(pr, out var repo, out var number) ? BoardPr.Format(repo, number) : pr;

    private async ValueTask<BoardPrStatus> Status(ReviewPull pull, BoardPrSyncSettings sync, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var ci = await Ci(pull, cancellationToken).ConfigureAwait(false);
        var conflict = pull.Mergeable is { } mergeable ? !mergeable : (bool?)null;
        return new BoardPrStatus(BoardPr.Format(pull.Repo, pull.Number), pull.Title, pull.Author, pull.Url, pull.Draft, BoardRadarRules.Review(pull), ci, conflict, pull.UpdatedAt,
            BoardRadarRules.Bucket(pull, ci, sync.Stale, now));
    }

    // why: the cache only; a missing head, a bad name or no summary on that head all read as "CI unknown", never as a failure of the board
    private async ValueTask<ReviewCi?> Ci(ReviewPull pull, CancellationToken cancellationToken)
    {
        if (pull.HeadSha is not { } sha || !ReviewPullRef.IsSha(sha) || ReviewPullRef.TryParse(pull.Repo, pull.Number) is not { } reference)
        {
            return null;
        }

        var summary = await summaries.Read(reference, sha, cancellationToken).ConfigureAwait(false);
        return summary.IsError ? null : summary.Value?.Ci;
    }
}
