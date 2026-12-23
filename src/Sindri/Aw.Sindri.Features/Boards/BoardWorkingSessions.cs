using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Boards;

/// <summary>Which of a card's linked sessions are at work now. A link outlives its session, so only the collector's latest pass says.</summary>
internal static class BoardWorkingSessions
{
    // why: the collector may have stopped; an old pass must not keep a card "working"
    private static readonly TimeSpan _fresh = TimeSpan.FromSeconds(60);

    /// <summary>The names a running session goes by: its ref, its id, and the name of the launch it belongs to.</summary>
    public static IReadOnlySet<string> Running(SessionSnapshot? snapshot, DateTimeOffset now)
    {
        var running = new HashSet<string>(StringComparer.Ordinal);
        if (snapshot is null || now - snapshot.ObservedAt > _fresh)
        {
            return running;
        }

        foreach (var session in snapshot.Sessions.Where(static s => s.State == SessionState.Running))
        {
            running.UnionWith(Names(session));
        }

        return running;
    }

    /// <summary>
    /// Whether an agent runs or asks on <paramref name="card"/>, linked to it or named after its issue. Without a fresh pass nobody can say, so any link counts.
    /// </summary>
    public static bool AtWork(BoardCardRow card, LocalWork local, SessionSnapshot? snapshot, DateTimeOffset now)
    {
        var linked = local.SessionsOf(card.Id, card.PrimaryPr, card.IssueKey).Select(BoardLiveSessionMetadata.BareId).ToHashSet(StringComparer.Ordinal);
        return snapshot is null || now - snapshot.ObservedAt > _fresh
            ? linked.Count > 0
            : snapshot.Sessions.Any(s => s.State is SessionState.Running or SessionState.Asking && (linked.Overlaps(Names(s)) || IsNamedAfter(card, s)));
    }

    /// <summary>How many of <paramref name="sessions"/> are in <paramref name="running"/>.</summary>
    public static int Count(IReadOnlyList<string> sessions, IReadOnlySet<string> running) =>
        sessions.Count(s => running.Contains(BoardLiveSessionMetadata.BareId(s)));

    private static bool IsNamedAfter(BoardCardRow card, ObservedSession session) =>
        BoardLiveSessionMetadata.MatchCardByIssueKey([card], BoardLiveSessionMetadata.ExtractIssueKey(session, worktree: null), session, worktree: null) is not null;

    private static string[] Names(ObservedSession session) =>
        session.LaunchId is { } launch ? [session.Ref.Id.Value, LaunchSessionName.For(launch)] : [session.Ref.Id.Value];
}
