using Aw.Sindri.Core.Graph.Timers;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.SweepLostSessions;

/// <summary>What keeps a quiet session from being ended as idle: a person who took the Step over, or a timer the session armed (issue 5555).</summary>
/// <param name="takeovers">Whether a person holds the Step.</param>
/// <param name="timers">The stored agent timers; null checks none.</param>
internal sealed class IdleHolds(StepTakeovers takeovers, IWorkflowTimers? timers = null)
{
    /// <summary>True when the session stays.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>Whether it is kept.</returns>
    internal async ValueTask<bool> Keeps(LaunchId launch, CancellationToken cancellationToken) =>
        await takeovers.Held(launch, cancellationToken).ConfigureAwait(false)
        || (timers is not null && await timers.IsArmedFor(launch, cancellationToken).ConfigureAwait(false) is { IsError: false, Value: true });
}
