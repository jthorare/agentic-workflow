using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Boards;

/// <summary>Whether an agent of a card ended its turn and left work of its own running. Only the Stop hook of a launch says so.</summary>
internal static class BoardOwnWork
{
    /// <summary>Since when, for the first of <paramref name="sessions"/> that waits so; null when none does.</summary>
    public static DateTimeOffset? Since(IReadOnlyList<string> sessions, SessionSnapshot? snapshot, ILaunchFiles? files, DateTimeOffset now)
    {
        // why: the files outlive a process that died, so only an agent that the latest pass lists counts
        if (files is null || BoardWorkingSessions.Fresh(snapshot, now) is not { } scan)
        {
            return null;
        }

        var linked = sessions.Select(BoardLiveSessionMetadata.BareId).ToHashSet(StringComparer.Ordinal);
        return scan.Sessions.Where(s => linked.Overlaps(BoardWorkingSessions.Names(s))).Min(s => Began(s, files));
    }

    // why: a prompt takes the turn-end mark away and a tool call takes the time away, so both say that the agent goes on
    private static DateTimeOffset? Began(ObservedSession session, ILaunchFiles files) =>
        session.LaunchId is { } launch && files.BackgroundRunning(launch) && files.TurnEndedAt(launch) is not null ? files.BackgroundSince(launch) : null;
}
