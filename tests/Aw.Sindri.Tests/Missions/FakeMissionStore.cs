using Aw.Kernel;
using Aw.Sindri.Core.Missions;

namespace Aw.Sindri.Tests.Missions;

internal sealed class FakeMissionStore : IMissionStore
{
    public ValueTask<Result<string>> Add(string repo, MissionPlan plan, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<string>>("msn_test");
}
