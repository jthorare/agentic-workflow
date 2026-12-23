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
            _ = running.Add(session.Ref.Id.Value);
            if (session.LaunchId is { } launch)
            {
                _ = running.Add(LaunchSessionName.For(launch));
            }
        }

        return running;
    }

    /// <summary>How many of <paramref name="sessions"/> are in <paramref name="running"/>.</summary>
    public static int Count(IReadOnlyList<string> sessions, IReadOnlySet<string> running) =>
        sessions.Count(s => running.Contains(BoardLiveSessionMetadata.BareId(s)));
}
