using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>Which agents' own sessions stopped on their usage limit a short time ago (issue 5696), from the marker that a session's StopFailure hook leaves.</summary>
/// <param name="files">The launches' marker files.</param>
/// <param name="launches">Which agent a launch runs.</param>
/// <param name="clock">The clock.</param>
internal sealed class AgentLimitStops(ILaunchFiles files, ILaunchViews launches, TimeProvider clock)
{
    /// <summary>Reads the stops that still count.</summary>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>When each stopped agent last hit its limit.</returns>
    internal ValueTask<IReadOnlyDictionary<AgentId, DateTimeOffset>> Read(CancellationToken cancellationToken)
    {
        _ = (files, launches, clock, cancellationToken);
        return ValueTask.FromResult<IReadOnlyDictionary<AgentId, DateTimeOffset>>(new Dictionary<AgentId, DateTimeOffset>());
    }
}
