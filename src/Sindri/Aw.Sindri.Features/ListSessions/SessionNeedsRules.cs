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

        SessionNeedsYou? best = null;
        foreach (var row in rows)
        {
            if (row.State != HomeState.Open || !Matches(session, row))
            {
                continue;
            }

            var candidate = Candidate(row, session.Lane);
            if (candidate is not null && (best is null || candidate.Rank < best.Rank))
            {
                best = candidate;
            }
        }

        return best;
    }

    private static SessionNeedsYou? Candidate(HomeRow row, string? sessionLane) => row.Kind switch
    {
        HomeKind.AgentLimited => new SessionNeedsYou("limited", LimitedRank, ReasonOf(row, sessionLane)),
        HomeKind.LaneRecycle => new SessionNeedsYou("recycle", RecycleRank, ReasonOf(row, sessionLane)),
        _ => null,
    };

    // why: a row that names a session is about that session only, also when another session now holds its lane
    private static bool Matches(ObservedSession session, HomeRow row)
    {
        var named = row.Links.Where(static l => string.Equals(l.Kind, "session", StringComparison.Ordinal)).Select(static l => l.Id.Value).ToList();
        if (named.Count > 0)
        {
            return named.Contains("session:" + session.Ref.Id.Value, StringComparer.Ordinal);
        }

        return session.Lane is { Length: > 0 } lane
            && row.Links.Any(l => string.Equals(l.Kind, "lane", StringComparison.Ordinal) && string.Equals(l.Id.Value, "lane:" + lane, StringComparison.Ordinal));
    }

    private static string ReasonOf(HomeRow row, string? sessionLane)
    {
        var lane = sessionLane ?? row.Links.FirstOrDefault(static l => string.Equals(l.Kind, "lane", StringComparison.Ordinal))?.Title;
        if (lane is { Length: > 0 } && row.Title.StartsWith(lane + ": ", StringComparison.OrdinalIgnoreCase))
        {
            return row.Title[(lane.Length + 2)..];
        }

        return row.Title;
    }
}
