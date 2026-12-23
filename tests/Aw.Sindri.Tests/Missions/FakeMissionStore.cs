using Aw.Kernel;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Missions;

namespace Aw.Sindri.Tests.Missions;

internal sealed class FakeMissionStore : IMissionStore
{
    public ValueTask<Result<MissionId>> Add(string repo, MissionPlan plan, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<MissionId>>(MissionId.From("msn_00000000000000000000000000"));
}
