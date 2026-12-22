using Aw.Meta.Core.Ids;

namespace Aw.Meta.Features.LaneRecycle;

// What a recycle will act on, once every refusal has been checked. SwitchTo is the agent routing.lanes assigns when it is not the one the lane runs.
internal sealed record RecyclePlan(string Team, string Lane, SessionId OldSession, long? OldTokens, string Digest, string? SwitchTo = null, string? SwitchModel = null)
{
    internal string Session => Team + "-" + Lane;

    internal string ContinueLine => "Read and continue from " + Digest;

    // A /clear already went through after lane-sessions was last written: OldSession is that dead id, and nothing has run in the live session yet.
    // The recycle then records the live id and continues, with no second /clear (#5400).
    internal bool AlreadyCleared { get; init; }

    internal bool IsMeta { get; init; }

    // The command that finishes or repeats this recycle; every give-up names it.
    internal string Command => CommandFor(Lane, Digest, IsMeta);

    internal static string CommandFor(string lane, string digest, bool isMeta) => $"aw-meta lane-recycle {lane} --digest '{digest}'{(isMeta ? " --detach" : string.Empty)}";

    // When the digest was last written and when the lane's current session started: the time lane-sessions recorded its id, or the sessions record's time when lane-sessions holds another id. For --dry-run (#2661).
    internal DateTimeOffset? DigestWrittenAt { get; init; }

    internal DateTimeOffset? SessionSince { get; init; }

    internal string? DigestTimes => DigestWrittenAt is { } written
        ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"digest last written {written.UtcDateTime:yyyy-MM-dd HH:mm:ss}Z")
            + (SessionSince is { } since ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"; lane's current session since {since.UtcDateTime:yyyy-MM-dd HH:mm:ss}Z") : "; lane's session start not recorded")
        : null;
}
