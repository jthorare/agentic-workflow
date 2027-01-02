using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Launches;

/// <summary>The timing rules of a launch request (UI spec E-1). Pure.</summary>
public static class LaunchRules
{
    /// <summary>How long a start may take once the launcher has taken it out of its queue, the time its worktree takes left out (<see cref="CheckoutLimit"/>).</summary>
    public static TimeSpan StartDeadline { get; } = TimeSpan.FromSeconds(60);

    /// <summary>How long a request may wait in the launcher's queue while other agents start. With the start itself it stays under <see cref="StalledAfter"/>.</summary>
    public static TimeSpan QueueLimit { get; } = TimeSpan.FromMinutes(5);

    /// <summary>How long a request stays fresh, its wait in the queue included: the launcher acts on it, or expires it as SND-LAUNCH-007, within this time.</summary>
    public static TimeSpan Deadline => QueueLimit + StartDeadline;

    /// <summary>How long a launch may take to start its session, without the time its worktree takes. It starts over once the worktree is there.</summary>
    public static TimeSpan LaunchLimit { get; } = TimeSpan.FromSeconds(30);

    /// <summary>How long a launch may take to make its worktree: a checkout takes as long as the repo is large and the computer busy, so it does not count against <see cref="LaunchLimit"/>.</summary>
    public static TimeSpan CheckoutLimit { get; } = TimeSpan.FromSeconds(120);

    /// <summary>How long past its deadline a request still counts as in flight: a launch cut at its limit is stopped, which may take 16 s, before its failure is written.</summary>
    public static TimeSpan StopGrace { get; } = TimeSpan.FromSeconds(20);

    /// <summary>How long after its request a launch has its outcome at the latest: its wait in the queue and its start, its worktree, its session and the stop of a launch that was cut. It stays under <see cref="StalledAfter"/>.</summary>
    public static TimeSpan SettledWithin => Deadline + CheckoutLimit + LaunchLimit + StopGrace;

    /// <summary>How long a session may stay silent before it ends as lost (API spec §8.1).</summary>
    public static TimeSpan LostAfter { get; } = TimeSpan.FromSeconds(120);

    /// <summary>How long a session may sit with its turn ended and no report before it ends as idle; a new prompt starts the clock over.</summary>
    public static TimeSpan IdleAfter { get; } = TimeSpan.FromSeconds(120);

    /// <summary>How long a session may sit idle with no hook saying why (the collector's snapshot alone), or after its one re-prompt, before it is nudged and then ended as idle.</summary>
    public static TimeSpan StalledAfter { get; } = TimeSpan.FromMinutes(10);

    /// <summary>Whether a session whose turn ended at <paramref name="turnEnded"/> has sat idle for <see cref="IdleAfter"/> by <paramref name="now"/>: the rule the idle sweep ends it by and health and Needs you show it by.</summary>
    /// <param name="turnEnded">When the turn ended.</param>
    /// <param name="now">The time now.</param>
    /// <returns>True from <see cref="IdleAfter"/> on.</returns>
    public static bool IdleTurn(DateTimeOffset turnEnded, DateTimeOffset now) => now - turnEnded >= IdleAfter;

    /// <summary>The longest gap between two silence sweeps that still counts as running normally (the sweep runs every 10 s); a longer one means the machine slept.</summary>
    public static TimeSpan SweepGap { get; } = TimeSpan.FromSeconds(60);

    /// <summary>How often a live session's usage is sampled (SCR E-28).</summary>
    public static TimeSpan UsageEvery { get; } = TimeSpan.FromSeconds(60);

    /// <summary>How often 'session wrap' sends a heartbeat (API spec §8.1).</summary>
    public static TimeSpan HeartbeatEvery { get; } = TimeSpan.FromSeconds(30);

    /// <summary>How long a session wrap goes on without an answered heartbeat before it ends its agent: nobody is watching what the agent spends.</summary>
    public static TimeSpan Lease => LaunchLease.Length;

    /// <summary>
    /// Whether a stop of Sindri ends the launch's session (issue 6025). By default it doesn't: the session goes on under its wrap, and the next start watches it again.
    /// A sandboxed session is ended, because its network runs through the process that stops.
    /// </summary>
    /// <param name="row">The launch.</param>
    /// <param name="agents">True when the stop asked for the agents to end (<c lang="bash">sindri stop --agents</c>).</param>
    /// <param name="keepOnStop">The profile's 'launch.keepOnStop'; null is true.</param>
    /// <returns>True for a live session that the stop ends.</returns>
    public static bool EndsOnStop(LaunchRow row, bool agents, bool? keepOnStop)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Live && (agents || keepOnStop == false || row.Sandbox is not null);
    }

    /// <summary>The row a resume addresses among one item's launches (newest first): the newest resumable one, unless a session of that agent still runs (a second agent on it would fight the first).</summary>
    /// <param name="rows">The launches, newest first.</param>
    /// <returns>The row, or null.</returns>
    public static LaunchRow? ResumeCandidate(IEnumerable<LaunchRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var list = rows as IReadOnlyList<LaunchRow> ?? [.. rows];
        var found = list.FirstOrDefault(static row => row.Resumable);
        return found is null || list.Any(row => row.Live && row.Target == found.Target) ? null : found;
    }

    /// <summary>True when <paramref name="row"/> is a request with no outcome that may still get one (SND-LAUNCH-008 counts only these).</summary>
    /// <param name="row">The launch.</param>
    /// <param name="now">The time now.</param>
    /// <returns>Whether it is in flight.</returns>
    public static bool InFlight(LaunchRow row, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.State == LaunchState.Requested && now - row.RequestedAt < SettledWithin;
    }
}
