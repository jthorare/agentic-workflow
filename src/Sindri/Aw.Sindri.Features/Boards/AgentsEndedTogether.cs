using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>Agents whose terminals went away at the same moment (issue 7063).</summary>
/// <param name="At">When the first of them ended.</param>
/// <param name="Closed">True when a terminal said that it was closed; false when Sindri only lost them all, as after a restart of the computer.</param>
/// <param name="Launches">The launches, in the order they ended.</param>
internal sealed record AgentsEndedTogether(DateTimeOffset At, bool Closed, IReadOnlyList<LaunchRow> Launches)
{
    /// <summary>The groups of the last day, newest first.</summary>
    /// <param name="launches">Every launch.</param>
    /// <param name="now">The time now.</param>
    public static IReadOnlyList<AgentsEndedTogether> Of(IEnumerable<LaunchRow> launches, DateTimeOffset now) => [];
}
