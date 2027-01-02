using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>Agents whose terminals went away at the same moment (issue 7063).</summary>
/// <param name="At">When the first of them ended.</param>
/// <param name="Closed">True when a terminal said that it was closed; false when Sindri only lost them all, as after a restart of the computer.</param>
/// <param name="Launches">The launches, in the order they ended.</param>
internal sealed record AgentsEndedTogether(DateTimeOffset At, bool Closed, IReadOnlyList<LaunchRow> Launches)
{
    // why: 31 terminals of one tmux server reported their end within 5 seconds, and an agent that ignores the closing is killed after 5 more
    private static readonly TimeSpan _apart = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan _week = TimeSpan.FromDays(7);

    /// <summary>How long the button is offered.</summary>
    internal static readonly TimeSpan Day = TimeSpan.FromHours(24);

    /// <summary>The groups of the last week, newest first. An agent that was done, that a person or Sindri ended, or that ended alone is in none.</summary>
    /// <param name="launches">Every launch.</param>
    /// <param name="now">The time now.</param>
    public static IReadOnlyList<AgentsEndedTogether> Of(IEnumerable<LaunchRow> launches, DateTimeOffset now)
    {
        var groups = new List<List<LaunchRow>>();
        // why: WentAway is false for a launch with no end
        foreach (var launch in launches.Where(l => WentAway(l.Ended) && now - l.Ended!.At < _week).OrderBy(static l => l.Ended!.At))
        {
            if (groups.Count > 0 && launch.Ended!.At - groups[^1][^1].Ended!.At <= _apart)   // why: only ended launches are in the loop
            {
                groups[^1].Add(launch);
            }
            else
            {
                groups.Add([launch]);
            }
        }

        // why: only ended launches are in a group
        return [.. groups.Where(static g => g.Count > 1)
            .Select(static g => new AgentsEndedTogether(g[0].Ended!.At, g.Exists(static l => l.Ended!.TerminalClosed), g))
            .Reverse()];
    }

    private static bool WentAway(LaunchEnd? end) => end is { Reason: SessionEndReason.Lost } or { Reason: SessionEndReason.Exit, TerminalClosed: true };
}
