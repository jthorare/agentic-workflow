using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Boards;

/// <summary>Which of a card's linked sessions are at work now. A link outlives its session, so only the collector's latest pass says.</summary>
internal static class BoardWorkingSessions
{
    // why: the collector may have stopped; an old pass must not keep a card "working"
    private static readonly TimeSpan _fresh = TimeSpan.FromSeconds(60);

    /// <summary>The names a running session goes by: its ref, its id, and the name of the launch it belongs to.</summary>
    public static IReadOnlySet<string> Running(SessionSnapshot? snapshot, DateTimeOffset now) => In(SessionState.Running, snapshot, now);

    /// <summary>The names of the sessions that wait for a person, as <see cref="Running"/> names them.</summary>
    public static IReadOnlySet<string> Asking(SessionSnapshot? snapshot, DateTimeOffset now) => In(SessionState.Asking, snapshot, now);

    private static HashSet<string> In(SessionState state, SessionSnapshot? snapshot, DateTimeOffset now)
    {
        var running = new HashSet<string>(StringComparer.Ordinal);
        if (Fresh(snapshot, now) is not { } scan)
        {
            return running;
        }

        foreach (var session in scan.Sessions.Where(s => s.State == state))
        {
            running.UnionWith(Names(session));
        }

        return running;
    }

    /// <summary>When the first of <paramref name="sessions"/> that is in <paramref name="state"/> got there; null when none is, or no source says.</summary>
    public static DateTimeOffset? Began(SessionState state, SessionSnapshot? snapshot, DateTimeOffset now, IReadOnlyList<string> sessions)
    {
        if (Fresh(snapshot, now) is not { } scan)
        {
            return null;
        }

        var linked = sessions.Select(BoardLiveSessionMetadata.BareId).ToHashSet(StringComparer.Ordinal);
        return scan.Sessions.Where(s => s.State == state && s.Since != default && linked.Overlaps(Names(s))).Min(static s => (DateTimeOffset?)s.Since);
    }

    /// <summary>The snapshot while it is fresh enough to say what the agents do now; else null.</summary>
    public static SessionSnapshot? Fresh(SessionSnapshot? snapshot, DateTimeOffset now) =>
        snapshot is not null && now - snapshot.ObservedAt <= _fresh ? snapshot : null;

    /// <summary>The live sessions on <paramref name="card"/>: linked to it, or named after its issue.</summary>
    public static IEnumerable<ObservedSession> On(BoardCardRow card, LocalWork local, SessionSnapshot scan)
    {
        var linked = local.SessionsOf(card.Id, card.PrimaryPr, card.IssueKey).Select(BoardLiveSessionMetadata.BareId).ToHashSet(StringComparer.Ordinal);
        return scan.Sessions.Where(s => linked.Overlaps(Names(s)) || IsNamedAfter(card, s));
    }

    /// <summary>How many of <paramref name="sessions"/> are in <paramref name="running"/>.</summary>
    public static int Count(IReadOnlyList<string> sessions, IReadOnlySet<string> running) =>
        sessions.Count(s => running.Contains(BoardLiveSessionMetadata.BareId(s)));

    private static bool IsNamedAfter(BoardCardRow card, ObservedSession session) =>
        BoardLiveSessionMetadata.MatchCardByIssueKey([card], BoardLiveSessionMetadata.ExtractIssueKey(session, worktree: null), session, worktree: null) is not null;

    /// <summary>The names one session goes by.</summary>
    public static string[] Names(ObservedSession session) =>
        session.LaunchId is { } launch ? [session.Ref.Id.Value, LaunchSessionName.For(launch)] : [session.Ref.Id.Value];
}
