using Aw.Kernel;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Launches;

/// <summary>
/// Whether a new agent of a card may go on in the worktree of an earlier one (issue 5696): only of the same card, work item and repo, never of a workflow
/// step, and only while the folder is there. A switch asks before it stops anything; the launch asks again.
/// </summary>
public interface ILaunchTakeovers
{
    /// <summary>The earlier launch, its repo's path and its folder.</summary>
    /// <param name="from">The earlier launch.</param>
    /// <param name="card">The card the new agent is for.</param>
    /// <param name="item">The work item the new agent goes on with.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The place, or SND-LAUNCH-004 with why nothing takes it over.</returns>
    public ValueTask<Result<LaunchTakeover>> Of(LaunchId from, BoardCardId? card, ItemId item, CancellationToken cancellationToken);
}
