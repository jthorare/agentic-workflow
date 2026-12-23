using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Missions;

namespace Aw.Sindri.Testing;

internal sealed class FakeMissionStore : IMissionStore
{
    private readonly SequentialIdGenerator _ids = new();

    public ValueTask<Result<MissionId>> Add(string repo, MissionPlan plan, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<MissionId>>(MissionId.New(_ids));
}
