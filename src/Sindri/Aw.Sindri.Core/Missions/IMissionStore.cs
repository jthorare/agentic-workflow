using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Missions;

/// <summary>The mission tables.</summary>
public interface IMissionStore
{
    /// <summary>Stores a new mission, its first revision and one card per stage, in one transaction.</summary>
    /// <param name="repo">The repo the mission changes.</param>
    /// <param name="plan">The checked plan.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The new mission's id.</returns>
    public ValueTask<Result<MissionId>> Add(string repo, MissionPlan plan, CancellationToken cancellationToken);
}
