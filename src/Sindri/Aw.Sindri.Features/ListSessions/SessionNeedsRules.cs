using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.ListSessions;

/// <summary>Matches open Home attention rows (limited, recycle) to live sessions (#3082).</summary>
internal static class SessionNeedsRules
{
    private const int LimitedRank = 1;
    private const int RecycleRank = 2;

    internal static SessionNeedsYou? For(ObservedSession session, IReadOnlyList<HomeRow> rows)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(rows);
        if (session.State == SessionState.Asking || rows.Count == 0)
        {
            return null;
        }

        return rows
            .Where(r => r.State == HomeState.Open && Matches(session, r))
            .Select(r => Candidate(r, session.Lane))
            .OfType<SessionNeedsYou>()
            .MinBy(static n => n.Rank);
    }

    private static SessionNeedsYou? Candidate(HomeRow row, string? sessionLane) => row.Kind switch
    {
        HomeKind.AgentLimited => new SessionNeedsYou("limited", LimitedRank, ReasonOf(row, sessionLane)),
        HomeKind.LaneRecycle => new SessionNeedsYou("recycle", RecycleRank, ReasonOf(row, sessionLane)),
        _ => null,
    };

    private static bool Matches(ObservedSession session, HomeRow row)
    {
        var sessionLink = "session:" + session.Ref.Id.Value;
        var laneLink = session.Lane is { Length: > 0 } lane ? "lane:" + lane : null;
        return row.Links.Any(l =>
            (string.Equals(l.Kind, "session", StringComparison.Ordinal) && string.Equals(l.Id.Value, sessionLink, StringComparison.Ordinal))
            || (laneLink is not null && string.Equals(l.Kind, "lane", StringComparison.Ordinal) && string.Equals(l.Id.Value, laneLink, StringComparison.Ordinal)));
    }

    private static string ReasonOf(HomeRow row, string? sessionLane)
    {
        var lane = sessionLane ?? row.Links.FirstOrDefault(static l => string.Equals(l.Kind, "lane", StringComparison.Ordinal))?.Title;
        return lane is { Length: > 0 } && row.Title.StartsWith(lane + ": ", StringComparison.OrdinalIgnoreCase)
            ? row.Title[(lane.Length + 2)..]
            : row.Title;
    }
}
