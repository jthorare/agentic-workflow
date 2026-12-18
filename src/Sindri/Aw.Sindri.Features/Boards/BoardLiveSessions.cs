using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Read-side composition of live agent sessions for one board: resolves each matching session's Rex block (from <see cref="HostInfo.RexBlock"/> first, falling back to
/// <see cref="IFleetStates"/>'s REX_BLOCK), attaches unlinked sessions to a stored card whose <see cref="BoardCardRow.IssueKey"/> matches, and synthesizes read-side
/// <see cref="BoardSessionOnlyCard"/> rows for remaining unbound live sessions on the board's repo. Never writes to the ledger.
/// </summary>
internal sealed class BoardLiveSessions
{
    private static readonly BoardLiveSessions _empty = new(new Dictionary<string, string>(StringComparer.Ordinal), [], []);

    private readonly Dictionary<string, string> _rexBySession;
    private readonly Dictionary<BoardCardId, List<string>> _extraCardSessions;

    private BoardLiveSessions(Dictionary<string, string> rexBySession, Dictionary<BoardCardId, List<string>> extraCardSessions, IReadOnlyList<BoardSessionOnlyCard> sessionOnly)
    {
        _rexBySession = rexBySession;
        _extraCardSessions = extraCardSessions;
        SessionOnly = sessionOnly;
    }

    /// <summary>Live sessions matching the board that are not linked to a stored card or open PR, sorted waiting -> running -> idle -> unknown, then key.</summary>
    public IReadOnlyList<BoardSessionOnlyCard> SessionOnly { get; }

    /// <summary>Resolves live sessions and Rex blocks for a board.</summary>
    public static BoardLiveSessions Resolve(BoardLiveSessionInputs inputs, SessionSnapshot? snapshot, IFleetStates fleet, CancellationToken cancellationToken)
    {
        if (snapshot is null || snapshot.Sessions.Count == 0)
        {
            return _empty;
        }

        var (linkedHere, linkedElsewhere) = PartitionLinks(inputs.BoardCards, inputs.UnboundPrs, inputs.Local);
        var relevant = CollectRelevant(snapshot.Sessions, inputs.Board, linkedHere, linkedElsewhere);
        if (relevant.Count == 0)
        {
            return _empty;
        }

        var rexBySession = ResolveRexBlocks(relevant, fleet, cancellationToken);
        var extraCardSessions = new Dictionary<BoardCardId, List<string>>();
        var sessionOnly = ClassifyUnlinked(inputs, relevant, linkedHere, rexBySession, extraCardSessions);
        return new BoardLiveSessions(rexBySession, extraCardSessions, sessionOnly);
    }

    /// <summary>Merges a stored card's explicit <see cref="LocalWork"/> sessions with any live sessions matched by issue key, without duplicates.</summary>
    public IReadOnlyList<string> SessionsFor(BoardCardId card, IReadOnlyList<string> linked)
    {
        if (!_extraCardSessions.TryGetValue(card, out var extras) || extras.Count == 0)
        {
            return linked;
        }

        var merged = new List<string>(linked.Count + extras.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in linked)
        {
            if (seen.Add(id))
            {
                merged.Add(id);
            }
        }

        foreach (var sessionRef in extras)
        {
            if (!seen.Contains(BoardLiveSessionMetadata.BareId(sessionRef)) && seen.Add(sessionRef))
            {
                merged.Add(sessionRef);
            }
        }

        return merged;
    }

    /// <summary>Distinct, sorted Rex blocks for <paramref name="sessions"/>.</summary>
    public IReadOnlyList<string> BlocksOf(IReadOnlyList<string> sessions) =>
        [.. sessions.Select(s => _rexBySession.GetValueOrDefault(s)).OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    private static List<BoardSessionOnlyCard> ClassifyUnlinked(
        BoardLiveSessionInputs inputs,
        List<ObservedSession> relevant,
        HashSet<string> linkedHere,
        Dictionary<string, string> rexBySession,
        Dictionary<BoardCardId, List<string>> extraCardSessions)
    {
        var sessionOnly = new List<BoardSessionOnlyCard>();
        var targetColumn = BoardLiveSessionMetadata.ResolveColumn(inputs.Board.Columns);
        foreach (var session in relevant)
        {
            if (linkedHere.Contains(session.Ref.Id.Value))
            {
                continue;
            }

            var worktree = BoardLiveSessionMetadata.WorktreeOf(session, inputs.Repos);
            var issueKey = BoardLiveSessionMetadata.ExtractIssueKey(session, worktree);
            if (BoardLiveSessionMetadata.MatchCardByIssueKey(inputs.BoardCards, issueKey, session, worktree) is { } matched)
            {
                AddExtraSession(extraCardSessions, matched.Id, session.Ref.ToString());
                continue;
            }

            sessionOnly.Add(Synthesize(session, targetColumn, worktree, issueKey, rexBySession));
        }

        sessionOnly.Sort(static (a, b) =>
        {
            var rank = StateRank(a.State).CompareTo(StateRank(b.State));
            return rank != 0 ? rank : StringComparer.Ordinal.Compare(a.Key, b.Key);
        });
        return sessionOnly;
    }

    private static BoardSessionOnlyCard Synthesize(
        ObservedSession session,
        string targetColumn,
        string? worktree,
        string? issueKey,
        Dictionary<string, string> rexBySession)
    {
        var refText = session.Ref.ToString();
        IReadOnlyList<string> rexBlocks = rexBySession.TryGetValue(refText, out var block) ? [block] : [];
        return new BoardSessionOnlyCard(
            BoardSessionOnlyCard.KeyPrefix + refText,
            targetColumn,
            BoardLiveSessionMetadata.CleanTitle(session, worktree, issueKey),
            issueKey,
            session.Ref.Provider.Value,
            session.State,
            [refText],
            rexBlocks,
            TmuxBacked: session.Host.Tmux is not null,
            Worktree: worktree);
    }

    private static (HashSet<string> LinkedHere, HashSet<string> LinkedElsewhere) PartitionLinks(
        IReadOnlyList<BoardCardRow> boardCards,
        IReadOnlyList<KeyValuePair<string, ReviewPull>> unboundPrs,
        LocalWork local)
    {
        var boardCardIds = boardCards.Select(static c => c.Id).ToHashSet();
        var boardPrs = boardCards.Select(static c => c.PrimaryPr).OfType<string>().Select(NormalPr)
            .Concat(unboundPrs.Select(static u => u.Key)).ToHashSet(StringComparer.Ordinal);
        var linkedHere = new HashSet<string>(StringComparer.Ordinal);
        var linkedElsewhere = new HashSet<string>(StringComparer.Ordinal);

        foreach (var link in local.Links)
        {
            if (IsOnThisBoard(link, boardCardIds, boardPrs))
            {
                _ = linkedHere.Add(link.Session.Value);
            }
            else if (IsBoundElsewhere(link, local.BoundByCard))
            {
                _ = linkedElsewhere.Add(link.Session.Value);
            }
        }

        return (linkedHere, linkedElsewhere);
    }

    private static bool IsOnThisBoard(SessionLinkRow link, HashSet<BoardCardId> boardCardIds, HashSet<string> boardPrs) =>
        (link.Card is { } cid && boardCardIds.Contains(cid))
        || (link.PrimaryPr is { } pr && boardPrs.Contains(NormalPr(pr)));

    private static bool IsBoundElsewhere(SessionLinkRow link, IReadOnlySet<string> boundByCard) =>
        link.Card is not null || (link.PrimaryPr is { } pr && boundByCard.Contains(NormalPr(pr)));

    private static List<ObservedSession> CollectRelevant(
        IReadOnlyList<ObservedSession> sessions,
        BoardRow board,
        HashSet<string> linkedHere,
        HashSet<string> linkedElsewhere)
    {
        var seen = new HashSet<SessionRef>();
        var list = new List<ObservedSession>();
        foreach (var session in sessions)
        {
            if (seen.Add(session.Ref) && IsRelevant(session, board, linkedHere, linkedElsewhere))
            {
                list.Add(session);
            }
        }

        return list;
    }

    private static bool IsRelevant(ObservedSession session, BoardRow board, HashSet<string> linkedHere, HashSet<string> linkedElsewhere) =>
        linkedHere.Contains(session.Ref.Id.Value)
        || (!linkedElsewhere.Contains(session.Ref.Id.Value)
            && (board.Repo is null || BoardWallCollector.MatchesRepo(session.Repo?.Value, board.Repo)));

    // why: HostInfo.RexBlock comes directly from the live process environment (preferred), and aw:fleet's REX_BLOCK is the fallback when HostInfo didn't capture it.
    private static Dictionary<string, string> ResolveRexBlocks(List<ObservedSession> sessions, IFleetStates fleet, CancellationToken cancellationToken)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        var missing = new List<SessionRef>();
        foreach (var session in sessions)
        {
            if (session.Host.RexBlock is { Length: > 0 } hostBlock && RexBlockId.IsValid(hostBlock))
            {
                RecordBlock(map, session.Ref, hostBlock);
            }
            else
            {
                missing.Add(session.Ref);
            }
        }

        if (missing.Count == 0 || fleet.Read(missing, cancellationToken) is not { IsError: false, Value: var files })
        {
            return map;
        }

        var missingSet = missing.ToHashSet();
        foreach (var file in files.Where(f => f.State != HookState.Ended && missingSet.Contains(new SessionRef(f.Provider, f.Session))))
        {
            if (file.Env.TryGetValue("REX_BLOCK", out var block) && RexBlockId.IsValid(block))
            {
                RecordBlock(map, new SessionRef(file.Provider, file.Session), block);
            }
        }

        return map;
    }

    private static void RecordBlock(Dictionary<string, string> map, SessionRef reference, string block)
    {
        map[reference.Id.Value] = block;
        map[reference.ToString()] = block;
    }

    private static void AddExtraSession(Dictionary<BoardCardId, List<string>> extra, BoardCardId card, string sessionRef)
    {
        if (!extra.TryGetValue(card, out var list))
        {
            list = [];
            extra[card] = list;
        }

        if (!list.Contains(sessionRef, StringComparer.Ordinal))
        {
            list.Add(sessionRef);
        }
    }

    private static int StateRank(SessionState state) => state switch
    {
        SessionState.Asking => 0,
        SessionState.Running => 1,
        SessionState.Idle => 2,
        SessionState.Unknown => 3,
        _ => 3,
    };

    private static string NormalPr(string pr) => BoardPr.TryParse(pr, out var repo, out var number) ? BoardPr.Format(repo, number) : pr;
}
