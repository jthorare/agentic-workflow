using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Core.Home;

/// <summary>
/// The 'agent-asking' rows (home spec §3.2, §5.1): one per live agent session whose state is asking and whose id is the agent's own. A row says why the session asks
/// and for which tool, never what it asked: the question rides on the session read and is not stored, and 'home.*' events are kept in the ledger.
/// </summary>
public static class HomeSessionRows
{
    /// <summary>The collector's name, which is each row's source.</summary>
    public const string SourceName = "home-sessions";

    /// <summary>The weight of 'asking' (home spec §4.2 defaults).</summary>
    public const int Weight = 6;

    private const string Prefix = "session:";

    /// <summary>The kinds the collector raises.</summary>
    public static IReadOnlySet<HomeKind> Kinds { get; } = new HashSet<HomeKind> { HomeKind.AgentAsking };

    /// <summary>The row id of a session: 'session:&lt;provider&gt;/&lt;id&gt;'.</summary>
    /// <param name="session">The session.</param>
    /// <returns>The id text.</returns>
    public static string IdText(SessionRef session) => Prefix + session;

    /// <summary>The rows for the asking sessions of <paramref name="snapshot"/>, in snapshot order.</summary>
    /// <param name="snapshot">The latest session snapshot.</param>
    /// <param name="team">The aw-meta read, or null when it was not read; with none, a row has no edges.</param>
    /// <param name="repo">The team repository's 'owner/name', or null: queue PRs are then keyed 'lane:ready:&lt;pr&gt;'.</param>
    /// <param name="readAt">When the collector read the snapshot.</param>
    /// <param name="scrubber">Scrubs the tool, lane and repo names before they reach a row.</param>
    /// <returns>The rows; none for a session whose id is a 'pid-...' stand-in.</returns>
    public static IReadOnlyList<HomeRaise> From(SessionSnapshot snapshot, MetaTeamRead? team, string? repo, DateTimeOffset readAt, ITextScrubber scrubber)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(scrubber);
        var source = new HomeSource(SourceName, readAt, Connection: null);
        var rows = new List<HomeRaise>();
        foreach (var session in snapshot.Sessions.Where(static s => s.State == SessionState.Asking && s.IdKnown))
        {
            if (Asking(session, team, repo, source, scrubber) is { } row)
            {
                rows.Add(row);
            }
        }

        return rows;
    }

    private static HomeRaise? Asking(ObservedSession session, MetaTeamRead? team, string? repo, HomeSource source, ITextScrubber scrubber)
    {
        if (!HomeRowId.TryFrom(IdText(session.Ref), out var id))
        {
            return null;
        }

        var lane = session.Lane is { } l ? scrubber.Scrub(l) : null;
        var where = session.Repo is { } repoName ? scrubber.Scrub(repoName.Value) : session.Ref.Provider.Value;
        var from = lane is null ? where : $"lane {lane}";
        var who = lane ?? where;
        var tool = session.Tool is { Length: > 0 } t ? scrubber.Scrub(t) : null;
        var title = Title(session.Reason, who, tool);
        var why = Why(session.Reason);
        var row = new HomeRow(
            id,
            Version: 1,
            HomeKind.AgentAsking,
            HomeGroup.NeedsYou,
            title,
            [new HomeFact(HomeFactKind.Why, why), new HomeFact(HomeFactKind.Ref, session.Ref.ToString()), new HomeFact(HomeFactKind.From, from)],
            WaitsOn: "you",
            session.Since,
            new HomeRank(Blocks: 0, Weight, SinceRank: 0, Position: 0),
            BlocksList: [],
            Links(session, lane),
            HomeState.Open,
            SnoozeUntil: null,
            DoneAt: null,
            Actions: ["reply", "open-terminal"],
            source);
        return new HomeRaise(row, Edges(id, lane, team, repo));
    }

    private static string Title(AskingReason? reason, string who, string? tool) => (reason, tool) switch
    {
        (AskingReason.Approval, { } named) => $"{who}: asks to run {named}",
        (AskingReason.Approval, null) => $"{who}: asks for approval",
        (AskingReason.Auth, _) => $"{who}: needs a login",
        _ => $"{who}: asks a question",
    };

    private static string Why(AskingReason? reason) => reason switch
    {
        null => "asking",
        AskingReason.Approval => "approval",
        AskingReason.Auth => "login",
        AskingReason.Input => "asking",
        _ => "asking",
    };

    // why: the PRs the session's lane sent 'ready' wait on it (item-of), the same edge a recycle row has; with no aw-meta read there are none
    private static IReadOnlyList<HomeEdge> Edges(HomeRowId id, string? lane, MetaTeamRead? team, string? repo)
    {
        if (lane is null || team is null || team.Unavailable is not null)
        {
            return [];
        }

        var tmux = team.Lanes.FirstOrDefault(l => string.Equals(l.Lane, lane, StringComparison.Ordinal))?.SessionName;
        return tmux is null
            ? []
            : [.. team.MergeQueue.Where(q => q.Pr > 0 && string.Equals(q.From, tmux, StringComparison.Ordinal)).Select(q => new HomeEdge(id.Value, HomeLaneRows.ReadyKey(repo, q.Pr), HomeEdgeKind.ItemOf))];
    }

    private static List<HomeLink> Links(ObservedSession session, string? lane)
    {
        var links = new List<HomeLink> { new("session", HomeRowId.From(IdText(session.Ref)), Title: null) };
        if (lane is not null && HomeRowId.TryFrom($"lane:{lane}", out var laneId))
        {
            links.Add(new HomeLink("lane", laneId, lane));
        }

        return links;
    }
}
