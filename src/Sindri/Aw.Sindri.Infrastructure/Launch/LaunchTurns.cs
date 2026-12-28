using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>What a launch's notes say about its turn.</summary>
internal static class LaunchTurns
{
    /// <summary>Whether the agent reported that its turn ended, and no turn began since.</summary>
    /// <param name="files">The launch notes.</param>
    /// <param name="launch">The launch.</param>
    /// <returns>False also for an agent that reports no turns.</returns>
    internal static bool TurnOver(this ILaunchFiles files, LaunchId launch) => (files.TurnEndedAt(launch) ?? files.TurnFailedAt(launch)) is not null;
}
